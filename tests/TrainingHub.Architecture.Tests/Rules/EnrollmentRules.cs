using System.Reflection;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What keeps a session's seats and its enrollments telling the same story, and who hears of them
/// (ADR 0127, ADR 0135, ADR 0136, ADR 0141, ADR 0142, ADR 0143, ADR 0172, ADR 0200,
/// ADR 0207, ADR 0209, ADR 0210, ADR 0211, ADR 0213).
/// </summary>
/// <remarks>
/// Two aggregates hold one fact between them: the session counts the seats taken, each enrollment
/// says who took one. Nothing in either can check the other, so the agreement is kept by who may
/// move a seat, and by the database settling the race the question before it cannot.
/// </remarks>
public sealed class EnrollmentRules
{
    private const string MakeUpDecision =
        "a participant marked absent catches up in one class of another session of the same training, as a guest who holds a place on that date alone, and the absence stays recorded";

    private const string HeldPlaceDecision =
        "a make-up proposal holds one place on that date for three days, counted by the host occurrence like a guest's, and a missed class gives three such proposals at most";

    /// <summary>
    /// No code takes or gives back a seat except the enrollment's domain service.
    /// </summary>
    /// <remarks>
    /// <see cref="TrainingSession.ReserveSeat"/> and <see cref="TrainingSession.ReleaseSeat"/> stay
    /// public, because the domain's own tests build sessions with seats taken. What is pinned is
    /// that no backend code calls them except <see cref="EnrollmentDomainService"/>, which moves the
    /// seat and the enrollment in the same step — read off the compiled bodies, because the
    /// question is a call rather than a dependency.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0127",
        "only the enrollment domain service reserves or releases a seat")]
    public void NoCode_MovesASeatExceptTheEnrollmentsDomainService()
        => CallsFromOutsideTheDomainService(
                (nameof(TrainingSession), nameof(TrainingSession.ReserveSeat)),
                (nameof(TrainingSession), nameof(TrainingSession.ReleaseSeat)),
                (nameof(TrainingSession), "ReleaseRemainingSeats"))
            .Select(call =>
                $"{call.Caller} calls {call.Called}. A seat moved without an enrollment is a count nobody can " +
                $"account for; go through {nameof(EnrollmentDomainService)}")
            .ShouldHold();

    /// <summary>Only the enrollment service consumes a private offer, including after closing.</summary>
    /// <remarks>A separate caller could increase occupancy and record consent without creating an enrollment.</remarks>
    [Fact]
    [ArchitectureRule("0192", "Only EnrollmentDomainService may exchange an offer for a seat.")]
    public void OnlyTheEnrollmentDomainService_ConsumesAnOffer()
        => CallsFromOutsideTheDomainService((nameof(TrainingSession), "TakeOfferedSeat"))
            .Select(call => $"{call.Caller} calls {call.Called}. Accept through {nameof(EnrollmentDomainService)}.")
            .ShouldHold();

    /// <summary>
    /// A seat that becomes free, is held for the first member waiting for it.
    /// </summary>
    /// <remarks>
    /// Asked of the compiled domain with two members waiting. Somebody who never waited asks for the seat in
    /// between, so an offer that announced a seat without reserving it would be caught.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0172",
        "Scheduling offers each available onsite seat to the first eligible member waiting for the whole session and holds it until acceptance, release or the deadline")]
    public async Task AReleasedSeat_IsHeldForTheFirstWaitingMember()
    {
        var (session, leaving) = await AFullRoomAsync(waiting: 2);

        EnrollmentDomainService.Withdraw(session, leaving, Moments.Now).ShouldBeSuccess();

        session.WaitingEntries.OrderBy(entry => entry.Position).Select(entry => entry.ExpiresAt is not null)
            .Should().Equal([true, false], "one seat is offered once, to whoever asked first (ADR 0172)");
        session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldContainError(TrainingSessionErrorCodes.SeatsExhausted);
    }

    /// <summary>
    /// Every ordinary offer lasts three days, or until enrollment closes.
    /// </summary>
    /// <remarks>
    /// Asked of the compiled domain far from the close and near it. The invitation sent after the close is
    /// asked beside them, because the two durations were once the same number written twice (ADR 0192).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0210",
        "A seat offered from the waiting list while enrollment is open is held for three days, or until enrollment closes when that comes first")]
    public async Task EveryOrdinaryOffer_LastsThreeDaysOrUntilTheClose()
    {
        var close = Moments.OpenEnrollment().ClosesAt;
        foreach (var (released, deadline) in new[]
                 {
                     (Moments.Now, Moments.Now.AddHours(72)),
                     (close.AddHours(-2), close)
                 })
        {
            var (session, leaving) = await AFullRoomAsync(waiting: 1);
            EnrollmentDomainService.Withdraw(session, leaving, released).ShouldBeSuccess();
            session.WaitingEntries.Single().ExpiresAt.Should().Be(deadline,
                "a member has three days to answer, and never past the close (ADR 0210)");
        }

        var (closed, _) = await AFullRoomAsync(waiting: 0);
        closed.InviteAfterClose(UserId.Generate(), DeliveryChoice.Remote, close).ShouldBeSuccess();
        closed.WaitingEntries.Single().ExpiresAt.Should().Be(close.AddHours(24),
            "an invitation sent after the close keeps its own twenty-four hours (ADR 0192, ADR 0210)");
    }

    /// <summary>
    /// A seat offered before the opening ends by the opening and uses up the member's priority.
    /// </summary>
    /// <remarks>
    /// Asked of the compiled domain with two members who waited, one seat and then a second new session, then with
    /// sessions published shortly before their opening. Each part would compile without the others: a seat offered to
    /// the last who asked, a deadline that outlives the opening and shuts out whoever comes first that day, a priority
    /// that serves the same member again elsewhere, or a seat nobody has the time to answer for.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0213",
        "For the ten days before a session opens to everybody, its onsite seats are offered to the members who asked for one in another session of the training and never got it, in the order of their requests, and an offer uses up that priority")]
    public async Task APriorityOffer_EndsByTheOpening_AndUsesUpThePriority()
    {
        var training = TrainingId.Generate();
        var (first, second) = (UserId.Generate(), UserId.Generate());
        var earlier = await Priorities.WaitedForAsync(training, first, second);
        var next = Priorities.Next(training, seats: 1);

        (await Priorities.ServeAsync(next, Priorities.Start.AddTicks(-1), earlier))
            .Should().BeEmpty("the members who waited are served ten days before the opening, and no sooner (ADR 0213)");
        await Priorities.ServeAsync(next, Priorities.Start, earlier);
        next.Session.WaitingEntries.Select(entry => (entry.Member, entry.ExpiresAt))
            .Should().Equal([(first, Priorities.Start.AddDays(7))], "who asked first is served first, for seven days (ADR 0213)");

        next.Session.ExpireOffers(Priorities.Start.AddDays(7)).ShouldBeSuccess();
        await Priorities.ServeAsync(next, Priorities.Start.AddDays(7), earlier);
        next.Session.WaitingEntries.Select(entry => (entry.Member, entry.ExpiresAt))
            .Should().Equal([(second, Priorities.Opening)], "the seat goes on to the next member, never past the opening (ADR 0213)");

        var another = Priorities.Next(training);
        (await Priorities.ServeAsync(another, Priorities.Start.AddDays(7), earlier, next))
            .Should().BeEmpty("silence used up one priority, and the other holds its seat already (ADR 0213)");

        async Task<IEnumerable<DateTimeOffset?>> DeadlinesOnceServedAsync(TimeSpan beforeTheOpening)
        {
            var late = TrainingId.Generate();
            var now = Priorities.Opening - beforeTheOpening;
            var soon = Priorities.Next(late, seats: 1, published: now);
            await Priorities.ServeAsync(soon, now, await Priorities.WaitedForAsync(late, first));
            return soon.Session.WaitingEntries.Select(entry => entry.ExpiresAt);
        }

        (await DeadlinesOnceServedAsync(TimeSpan.FromDays(2)))
            .Should().Equal([Priorities.Opening], "the first members served have until the opening when it comes first (ADR 0213)");
        (await DeadlinesOnceServedAsync(TimeSpan.FromHours(24)))
            .Should().Equal([Priorities.Opening], "twenty-four hours are enough to answer (ADR 0213)");
        (await DeadlinesOnceServedAsync(TimeSpan.FromHours(24) - TimeSpan.FromTicks(1)))
            .Should().BeEmpty("nobody is served with less than twenty-four hours to answer (ADR 0213)");
    }

    // Both seats of the room taken, one of them by the participant answered, and members waiting for one.
    private static async Task<(TrainingSession Session, Enrollment Participant)> AFullRoomAsync(int waiting)
    {
        var (session, _) = Sessions.PublishedOverTwoDays(Deliveries.Hybrid(onsiteSeats: 2));
        var participant = await EnrollAsync(session);
        await EnrollAsync(session);
        for (var member = 0; member < waiting; member++)
        {
            (await EnrollmentDomainService.JoinWaitingListAsync(session, UserId.Generate(), null,
                new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        }

        return (session, participant);
    }

    /// <summary>
    /// No code changes the seat a participant holds for one occurrence except the enrollments'
    /// domain service.
    /// </summary>
    /// <remarks>
    /// A change has two sides: the occurrence's count moves on the session, and the change is kept
    /// on the enrollment, whose history is the seat it holds that day. Either side called alone
    /// compiles, and leaves a day counting a seat no enrollment holds, or an enrollment holding a
    /// seat no day counts. <c>Enrollment.ChangeSeat</c> is internal, so it is named here by its
    /// name rather than by a symbol this assembly cannot see.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0142",
        "each occurrence counts its own seats, and only the enrollments' domain service changes the seat of a day")]
    public void NoCode_ChangesTheSeatOfADayExceptTheEnrollmentsDomainService()
        => CallsFromOutsideTheDomainService(
                (nameof(TrainingSession), nameof(TrainingSession.MoveSeat)),
                (nameof(Enrollment), "ChangeSeat"))
            .Select(call =>
                $"{call.Caller} calls {call.Called}. A day's count and the enrollment's history move in one " +
                $"step or disagree; go through {nameof(EnrollmentDomainService)}.{nameof(EnrollmentDomainService.ChangeSeat)}")
            .ShouldHold();

    /// <summary>
    /// No code declines an occurrence for a participant except the enrollments' domain service.
    /// </summary>
    /// <remarks>
    /// The refusal has two sides, as a change of seat has: the session gives back the seat of that
    /// day alone, and the enrollment remembers why it holds none. Either called alone compiles, and
    /// leaves a seat nobody may take or an enrollment expected in a room that no longer counts it.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0196",
        "a participant may decline one occurrence moved since they enrolled, until its new start, and their enrollment goes on for the others")]
    public void NoCode_DeclinesAnOccurrenceExceptTheEnrollmentsDomainService()
        => CallsFromOutsideTheDomainService(
                (nameof(TrainingSession), "ReleaseOccurrenceSeat"),
                (nameof(Enrollment), "DeclineOccurrence"))
            .Select(call =>
                $"{call.Caller} calls {call.Called}. The seat given back and the refusal are one step; go through " +
                $"{nameof(EnrollmentDomainService)}.{nameof(EnrollmentDomainService.DeclineOccurrence)}")
            .ShouldHold();

    /// <summary>
    /// No code gives a participant of another session a place except the enrollments' domain service.
    /// </summary>
    /// <remarks>
    /// The make-up and the place are two sides of one step, on two aggregates, from the proposal on. A place
    /// taken without a proposal is held for nobody, one given back on a single side is given back twice or
    /// never, and a booking without its place promises a seat the room may not have.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0200", MakeUpDecision)]
    [ArchitectureRule("0211", HeldPlaceDecision)]
    public void NoCode_SeatsAGuestExceptTheEnrollmentsDomainService()
        => CallsFromOutsideTheDomainService(
                (nameof(TrainingSession), "SeatAGuest"),
                (nameof(TrainingSession), "MoveAGuest"),
                (nameof(TrainingSession), "ReleaseAGuest"),
                (nameof(TrainingSession), "SeatInPlaceOfTheirHolds"),
                (nameof(MakeUp), "Propose"),
                (nameof(MakeUp), "Lapse"),
                (nameof(MakeUp), "Book"),
                (nameof(MakeUp), "Move"),
                (nameof(MakeUp), "GiveWayToTheirEnrollment"))
            .Select(call =>
                $"{call.Caller} calls {call.Called}. The make-up and the place held for it are one step; go through " +
                $"{nameof(EnrollmentDomainService)}")
            .ShouldHold();

    /// <summary>
    /// A proposal, holds one place for three days, and the third one is the last.
    /// </summary>
    /// <remarks>
    /// Asked of the compiled domain in a room of ten: the place is counted from the proposal, given back
    /// when nobody answered, and refused while it would put a minimum of ten out of reach. A proposal that
    /// held nothing again would compile, and would let the room fill up while the participant answers.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0211", HeldPlaceDecision)]
    public async Task AProposal_HoldsOnePlaceForThreeDays_AndTheThirdIsTheLast()
    {
        var (session, enrollment, sheet) = AMissedClass(reported: true);
        var host = AHostOfTen(session, minimum: 9);
        var day = host.Occurrences.Single();
        List<MakeUp> earlier = [];
        for (var proposal = 1; proposal <= 3; proposal++)
        {
            var asked = sheet.Schedule.EndsAt.AddMinutes(proposal);
            var makeUp = (await RequestMakeUpAsync(session, enrollment, sheet, earlier, asked)).ShouldBeSuccess();
            earlier.Add(makeUp);
            (await ProposeAsync(host, makeUp, enrollment, asked)).ShouldBeSuccess();

            makeUp.ConfirmBy.Should().Be(asked.AddDays(3), "the participant has three days to answer (ADR 0211)");
            day.Occupancy.Onsite.Should().Be(1, "the place is held from the proposal on (ADR 0211)");
            (proposal == 3
                ? EnrollmentDomainService.LapseMakeUp(host, makeUp, asked.AddDays(3))
                : EnrollmentDomainService.CancelMakeUp(host, makeUp, asked)).ShouldBeSuccess();
            day.Occupancy.Onsite.Should().Be(0, "a place declined or left without an answer is given back (ADR 0211)");
        }

        (await RequestMakeUpAsync(session, enrollment, sheet, earlier, sheet.Schedule.EndsAt.AddDays(4)))
            .ShouldContainError(MakeUpErrorCodes.NoProposalLeft);

        var (other, absent, otherSheet) = AMissedClass(reported: true);
        var request = (await RequestMakeUpAsync(other, absent, otherSheet, [], otherSheet.Schedule.EndsAt)).ShouldBeSuccess();
        (await ProposeAsync(AHostOfTen(other, minimum: 10), request, absent, otherSheet.Schedule.EndsAt))
            .ShouldContainError(TrainingSessionErrorCodes.GuestsLeaveTooFewSeats);
    }

    /// <summary>
    /// A make-up names the enrollment marked absent, and never the account behind it.
    /// </summary>
    /// <remarks>
    /// The enrollment forgets its participant 31 days after its operational window (ADR 0184). An
    /// account copied here would outlive that, in a row no retention rule reads.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0200", MakeUpDecision)]
    public void AMakeUp_NamesTheEnrollment_AndNeverTheAccount()
    {
        var properties = typeof(MakeUp).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        properties.Should().Contain(property => property.PropertyType == typeof(EnrollmentId),
            "whose absence it is goes through the enrollment (ADR 0200)");
        properties.Where(property => property.PropertyType == typeof(UserId))
            .Select(property => $"{nameof(MakeUp)}.{property.Name} names an account; ask the enrollment who its participant is (ADR 0200)")
            .ShouldHold();
    }

    /// <summary>
    /// Only a reported absence, is made up.
    /// </summary>
    /// <remarks>
    /// Asked of the compiled domain with one absence, without its report and then with it. A request
    /// that forgot the report would let whoever stayed away without a word choose another date.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0207",
        "a participant may ask to make up a class only when they reported, before it began, that they would miss it, whatever administration decided about that report")]
    public async Task OnlyAReportedAbsence_IsMadeUp()
    {
        (await RequestMakeUpAsync(reported: false)).ShouldContainError(MakeUpErrorCodes.AbsenceNotReported);
        (await RequestMakeUpAsync(reported: true)).ShouldBeSuccess();
    }

    /// <summary>
    /// Only a withdrawal takes in the invitation recorded while it was being saved.
    /// </summary>
    /// <remarks>
    /// Read off the compiled bodies, of the port and of its adapter. The question is what makes a
    /// second save possible: without it the versions read first are refused again. Another action
    /// that asked it would be retried on an enrollment its caller never read (ADR 0164).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0209",
        "a withdrawal that lost its save to the invitation to confirm, and to nothing else, is saved once more, and no other action is saved again")]
    public void OnlyAWithdrawal_TakesInTheInvitationRecordedMeanwhile()
    {
        const string Question = nameof(IEnrollmentRepository.AcceptConcurrentInvitationAsync);
        var withdrawal = $"{typeof(EnrollmentChange).FullName}.{nameof(EnrollmentChange.WithdrawAsync)}";

        new[] { nameof(IEnrollmentRepository), nameof(EnrollmentRepository) }
            .SelectMany(repository => CompiledCalls.To(Solution.Backend, repository, Question))
            .Select(caller => $"{caller.Owner}.{caller.Name}")
            .Distinct()
            .Selected($"caller of {nameof(IEnrollmentRepository)}.{Question}")
            .Where(caller => caller != withdrawal)
            .Select(caller =>
                $"{caller} calls {nameof(IEnrollmentRepository)}.{Question}. Only {withdrawal} does: every other " +
                "action that loses a race answers the conflict, so that whoever asked reads again before deciding (ADR 0209)")
            .ShouldHold();
    }

    private static Task<Result<MakeUp>> RequestMakeUpAsync(bool reported)
    {
        var (session, enrollment, sheet) = AMissedClass(reported);

        return RequestMakeUpAsync(session, enrollment, sheet, [], sheet.Schedule.EndsAt);
    }

    private static Task<Result<MakeUp>> RequestMakeUpAsync(
        TrainingSession session, Enrollment enrollment, AttendanceSheet sheet, IReadOnlyCollection<MakeUp> earlier, DateTimeOffset now)
        => EnrollmentDomainService.RequestMakeUpAsync(
            MakeUpId.Generate(), session, enrollment, sheet, earlier, [], null, new EnrollmentQuestions(), now);

    private static Task<Result> ProposeAsync(TrainingSession host, MakeUp makeUp, Enrollment enrollment, DateTimeOffset now)
        => EnrollmentDomainService.ProposeMakeUpAsync(
            host, host.Occurrences.Single().Id, makeUp, enrollment, host.TrainerId, new EnrollmentQuestions(), now);

    private static (TrainingSession Session, Enrollment Enrollment, AttendanceSheet Sheet) AMissedClass(bool reported)
    {
        var (session, _) = Sessions.PublishedWeekly();
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
        var missed = session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        if (reported)
        {
            enrollment.ChangeAbsence(session, missed.Id, enrollment.Participant, false, Moments.Now).ShouldBeSuccess();
        }

        var sheet = AttendanceSheet.Open(session, missed.Id, [enrollment], missed.Schedule.StartsAt).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, UserId.Generate(), missed.Schedule.StartsAt).ShouldBeSuccess();
        sheet.Close(missed.Schedule.EndsAt).ShouldBeSuccess();

        return (session, enrollment, sheet);
    }

    // Another session of the same training, in a room of ten alone, with nobody enrolled.
    private static TrainingSession AHostOfTen(TrainingSession session, int minimum)
    {
        var (host, calendar) = Sessions.ReadyDraft(Deliveries.Onsite(10), session.TrainingId, Moments.ScheduleIn(days: 40));
        host.ChangeMinimumParticipants(MinimumParticipants.Create(minimum).ShouldBeSuccess()).ShouldBeSuccess();
        host.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();

        return host;
    }

    // Who calls one of the named behaviors without being the enrollments' domain service, read off
    // the compiled bodies because the question is a call rather than a dependency. Every behavior
    // named has to be called by somebody: one that nothing calls would be checked by nothing.
    private static IEnumerable<(string Caller, string Called)> CallsFromOutsideTheDomainService(
        params (string Type, string Method)[] behaviors)
    {
        var service = typeof(EnrollmentDomainService).FullName;
        var calls = behaviors
            .SelectMany(behavior => CompiledCalls.To(Solution.Backend, behavior.Type, behavior.Method)
                .Select(caller => (caller.Owner, Caller: $"{caller.Owner}.{caller.Name}", Called: $"{behavior.Type}.{behavior.Method}")))
            .ToList();

        calls.Select(call => call.Called).Distinct().Should().BeEquivalentTo(
            behaviors.Select(behavior => $"{behavior.Type}.{behavior.Method}"),
            "the domain service itself moves seats; a rule that finds no caller checks nothing");

        return calls.Where(call => call.Owner != service).Select(call => (call.Caller, call.Called));
    }

    /// <summary>
    /// Only the room has a capacity: nothing Scheduling models, asks or answers counts the seats of
    /// a remote room.
    /// </summary>
    /// <remarks>
    /// Read off the types: the domain declares a <see cref="Capacity"/> for the session's room and one
    /// for the room a single occurrence moved to (ADR 0195), and no property of the backend names a capacity or seats left for a remote room. A
    /// remote capacity brought back as a field would compile, and would refuse a member a seat for a
    /// limit nothing imposes (ADR 0141).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0141", "only the room has a capacity. A remote room holds whoever joins it, and nothing counts its seats")]
    public void OnlyTheRoom_HasACapacity()
    {
        const BindingFlags declared =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;

        var capacities = Solution.SchedulingDomain.DeclaredTypes()
            .SelectMany(type => type.GetProperties(declared)
                .Where(property => property.PropertyType == typeof(Capacity))
                .Select(property => $"{type.Name}.{property.Name}"))
            .ToList();

        capacities.Should().Equal(
            [
                $"{nameof(DeliveryConfiguration)}.{nameof(DeliveryConfiguration.OnsiteCapacity)}",
                $"{nameof(OccurrenceVenue)}.{nameof(OccurrenceVenue.Capacity)}"
            ],
            "a room's capacity is the only one a session or an occurrence has (ADR 0141, ADR 0195)");

        Solution.Backend.DeclaredTypes()
            .SelectMany(type => type.GetProperties(declared).Select(property => (Type: type, Property: property)))
            .Selected("property the backend declares")
            .Where(entry => entry.Property.Name.Contains("Remote", StringComparison.Ordinal)
                            && (entry.Property.Name.Contains("Capacity", StringComparison.Ordinal)
                                || entry.Property.Name.Contains("SeatsLeft", StringComparison.Ordinal)))
            .Select(entry =>
                $"{entry.Type.FullName}.{entry.Property.Name} counts the seats of a remote room. A remote room " +
                "holds whoever joins it: only the room has a capacity (ADR 0141)")
            .ShouldHold();
    }

    /// <summary>
    /// The database refuses a second enrollment holding a seat for one member in one session.
    /// </summary>
    /// <remarks>
    /// The use case asks first, and two requests can both pass the question; the filtered unique
    /// index is what lets exactly one of them commit. Filtered on the confirmed status, so a member
    /// who withdrew can enroll again in a new enrollment while the first one is kept.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0127",
        "one enrollment per member and session holds a seat, which the use case asks and a filtered unique index settles")]
    public void TheDatabase_HoldsOneSeatPerMemberAndSession()
    {
        using var context = new SchedulingDbContext(new DbContextOptionsBuilder<SchedulingDbContext>()
            .UseSqlServer("Server=model-only;Database=model-only")
            .Options);

        var indexes = context.Model.FindEntityType(typeof(Enrollment))!.GetIndexes();

        indexes.Should().Contain(
            index => index.IsUnique
                     && index.Properties.Select(property => property.Name)
                         .SequenceEqual(new[] { nameof(Enrollment.TrainingSessionId), nameof(Enrollment.Participant) })
                     && index.GetFilter() == "[Status] = 'Confirmed'",
            "a seat per member and session is settled by the database, among the enrollments that hold one");
    }

    /// <summary>
    /// A canceled session, ends its enrollments in the transaction that canceled it.
    /// </summary>
    /// <remarks>
    /// The reaction is a handler of the domain event, which the unit of work dispatches before its
    /// save, so the enrollments are written by the save that canceled the session (ADR 0002). A
    /// consumer of the published fact would run after the commit, leaving a moment in which a
    /// participant holds a seat in a session that no longer takes place, and the notice could be
    /// composed in it (ADR 0135).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0135",
        "a canceled session ends the enrollments that still held a seat in it, in the transaction that canceled it")]
    public void ACanceledSession_EndsItsEnrollments_InTheTransactionThatCanceledIt()
    {
        var applicationTypes = Solution.Applications.DeclaredTypes();

        var inTheTransaction = applicationTypes
            .Where(type => typeof(IDomainEventHandler<TrainingSessionCanceledDomainEvent>).IsAssignableFrom(type))
            .Selected("handler of a canceled session's domain event")
            .Where(TakesTheEnrollments);

        var afterTheCommit = applicationTypes
            .Where(type => typeof(IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>).IsAssignableFrom(type))
            .Where(TakesTheEnrollments)
            .Select(handler => $"{handler.Name} changes enrollments after the commit, from the published fact");

        (inTheTransaction.Any()
                ? afterTheCommit
                : afterTheCommit.Append(
                    "no handler of TrainingSessionCanceledDomainEvent takes IEnrollmentRepository, so a canceled " +
                    "session leaves its enrollments holding seats in it"))
            .ShouldHold();
    }

    private static bool TakesTheEnrollments(Type handler) =>
        handler.GetConstructors()
            .SelectMany(constructor => constructor.GetParameters())
            .Any(parameter => parameter.ParameterType == typeof(IEnrollmentRepository));

    /// <summary>
    /// An erased account's seat, is announced to nobody.
    /// </summary>
    /// <remarks>
    /// Asked of the domain itself, the way the settlement's rule asks it (ADR 0123): the decision is
    /// which door raises the event, and only the domain can answer that. The participant's own
    /// withdrawal is asked beside it, so the rule cannot pass by nothing being raised at all.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0136",
        "a seat given back because the account was erased is announced to nobody")]
    public async Task AnErasedAccountsSeat_IsAnnouncedToNobody()
    {
        var (session, _) = Sessions.Published();
        var erased = await EnrollAsync(session);
        var withdrawn = await EnrollAsync(session);
        erased.ClearDomainEvents();
        withdrawn.ClearDomainEvents();

        EnrollmentDomainService.WithdrawTheErasedAccount(session, erased, Moments.Now).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(session, withdrawn, Moments.Now).ShouldBeSuccess();

        erased.DomainEvents.Should().BeEmpty(
            "the participant of an erased account chose nothing, and the erasure is a fact of its own (ADR 0136)");
        withdrawn.DomainEvents.OfType<ParticipantWithdrewDomainEvent>().Should().ContainSingle(
            "a participant's own withdrawal is announced, which is what makes the silence above a decision");
    }

    /// <summary>
    /// Every seat change, is told to the trainer and confirmed to the member.
    /// </summary>
    /// <remarks>
    /// For each fact about a seat, one consumer reads the trainer's account and another reads the
    /// member's alone: the trainer's notice and the member's confirmation are two readers, and
    /// neither stands in for the other (ADR 0136).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0136",
        "every seat a member takes or gives back by their own choice is told to the session's trainer and confirmed to the member")]
    public void EverySeatChange_IsToldToTheTrainerAndConfirmedToTheMember()
        => FactsNotToldToBoth(typeof(ParticipantEnrolledIntegrationEvent), typeof(ParticipantWithdrewIntegrationEvent))
            .ShouldHold();

    /// <summary>
    /// Every change of seat for a day, is told to the trainer and confirmed to the participant.
    /// </summary>
    /// <remarks>
    /// The third fact about a seat is held to what the first two are: one consumer reads the
    /// trainer's account, and another reads the participant's alone (ADR 0143).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0143",
        "a change of seat for one occurrence is told to the session's trainer and confirmed to the participant")]
    public void EveryChangeOfSeatForADay_IsToldToTheTrainerAndConfirmedToTheParticipant()
        => FactsNotToldToBoth(typeof(ParticipantChangedSeatIntegrationEvent)).ShouldHold();

    /// <summary>
    /// A seat already held, is announced to nobody.
    /// </summary>
    /// <remarks>
    /// Asked of the domain itself, as the erased account's silence is: the decision is which request
    /// raises the event. The recorded change is asked beside it, so the rule cannot pass by nothing
    /// being raised at all.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0143", "asking for the seat already held announces nothing")]
    public async Task ASeatAlreadyHeld_IsAnnouncedToNobody()
    {
        var (session, _) = Sessions.PublishedOverTwoDays();
        var day = session.Occurrences.First().Id;
        var enrollment = await EnrollAsync(session);
        enrollment.ClearDomainEvents();

        EnrollmentDomainService.ChangeSeat(session, enrollment, day, DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();

        enrollment.DomainEvents.Should().BeEmpty(
            "a participant who asks for the seat they hold changed nothing, and nobody is written to about nothing (ADR 0143)");

        EnrollmentDomainService.ChangeSeat(session, enrollment, day, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();

        enrollment.DomainEvents.Should().ContainSingle().Which.Should().BeOfType<ParticipantChangedSeatDomainEvent>(
            "a recorded change is announced, which is what makes the silence above a decision");
    }

    // For each fact about a seat, what is missing between the trainer's notice and the member's
    // confirmation: two readers, neither standing in for the other.
    private static IEnumerable<string> FactsNotToldToBoth(params Type[] facts)
    {
        var consumers = Solution.Applications.DeclaredTypes()
            .Where(type => !type.IsAbstract)
            .ToArray();

        return facts.SelectMany(fact =>
        {
            var ofTheFact = consumers
                .Where(type => typeof(IIntegrationEventHandler<>).MakeGenericType(fact).IsAssignableFrom(type))
                .ToArray();

            return new[]
            {
                ofTheFact.Any(consumer => Takes(consumer, typeof(ITrainerAccountQuery)))
                    ? null
                    : $"no consumer of {fact.Name} reads the trainer's account, so the trainer is not told",
                ofTheFact.Any(consumer => Takes(consumer, typeof(IParticipantAccountQuery))
                                          && !Takes(consumer, typeof(ITrainerAccountQuery)))
                    ? null
                    : $"no consumer of {fact.Name} reads the member's account alone, so the member is not sent a confirmation"
            }.OfType<string>();
        });
    }

    private static bool Takes(Type consumer, Type dependency) =>
        consumer.GetConstructors()
            .SelectMany(constructor => constructor.GetParameters())
            .Any(parameter => parameter.ParameterType == dependency);

    private static async Task<Enrollment> EnrollAsync(TrainingSession session) =>
        (await EnrollmentDomainService.EnrollAsync(
            session,
            EnrollmentId.Generate(),
            UserId.Create(Guid.NewGuid()),
            null,
            DeliveryChoice.Onsite,
            new ParticipantVerifications(),
            new EnrollmentQuestions(),
            Moments.Now)).ShouldBeSuccess();
}

