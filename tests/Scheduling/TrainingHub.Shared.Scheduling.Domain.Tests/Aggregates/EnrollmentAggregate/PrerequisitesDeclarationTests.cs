using AwesomeAssertions;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.EnrollmentAggregate;

/// <summary>
/// ENR-90 to ENR-92. Every way to a seat passes the same step: the member confirms the prerequisites
/// the training states, and the enrollment keeps what they declared.
/// </summary>
public sealed class PrerequisitesDeclarationTests
{
    private static readonly StatedPrerequisites Stated = Prerequisites.Of("Basic SQL");
    private static readonly PrerequisitesReference Outdated = Prerequisites.Of("None").Reference;

    /// <summary>The ways a member takes a seat.</summary>
    public enum Way
    {
        /// <summary>Enrolling while enrollment is open.</summary>
        Enrollment,

        /// <summary>Accepting the seat the waiting list offers.</summary>
        SeatOffer,

        /// <summary>Accepting the trainer's invitation after the close.</summary>
        LateInvitation,

        /// <summary>Changing sessions.</summary>
        Transfer,
    }

    /// <summary>What makes a session refuse a seat to anybody new.</summary>
    public enum Closure
    {
        /// <summary>Its training left the offer: it goes on for the participants it has.</summary>
        KeptForItsParticipants,

        /// <summary>Its enrollment period is over.</summary>
        EnrollmentClosed,

        /// <summary>Every seat in its room is taken.</summary>
        FullRoom,

        /// <summary>It is held remotely, and the member asks for the room.</summary>
        NoSuchSeat,
    }

    /// <summary>
    /// Without the declaration, or with one about another text, no seat moves and nothing is
    /// announced; the same request with the current text then takes the seat and keeps it.
    /// </summary>
    /// <param name="way">How the member takes the seat.</param>
    [Theory]
    [InlineData(Way.Enrollment)]
    [InlineData(Way.SeatOffer)]
    [InlineData(Way.LateInvitation)]
    [InlineData(Way.Transfer)]
    public async Task EveryWayToASeat_AsksForTheDeclaration_BeforeAnythingChanges(Way way)
    {
        var (session, now, replaced, take) = await PreparedAsync(way);
        var taken = session.Occupancy.Total;
        var waiting = session.WaitingEntries.Count;

        (await take(Stated, null)).ShouldContainError(EnrollmentErrorCodes.PrerequisitesNotConfirmed);
        (await take(Stated, Outdated)).ShouldContainError(EnrollmentErrorCodes.PrerequisitesChanged);

        session.Occupancy.Total.Should().Be(taken);
        session.WaitingEntries.Should().HaveCount(waiting);
        session.DomainEvents.Should().BeEmpty();
        session.LateApprovals.Should().OnlyContain(approval => approval.AcceptedAt == null);
        if (replaced is not null)
        {
            replaced.Status.Should().Be(EnrollmentStatus.Confirmed);
            replaced.DomainEvents.Should().BeEmpty();
        }

        var enrollment = (await take(Stated, Stated.Reference)).ShouldBeSuccess();

        enrollment.PrerequisitesDeclaration.Should().Be(PrerequisitesDeclaration.Create("Basic SQL", now).ShouldBeSuccess());
        enrollment.PrerequisitesDeclaration.DeclaredAt.Should().Be(enrollment.EnrolledAt);
        session.Occupancy.Total.Should().Be(taken + 1);
    }

    /// <summary>
    /// A training that states none asks nothing on any way, and a reference sent all the same is no
    /// declaration: nobody declares what was not asked.
    /// </summary>
    /// <param name="way">How the member takes the seat.</param>
    [Theory]
    [InlineData(Way.Enrollment)]
    [InlineData(Way.SeatOffer)]
    [InlineData(Way.LateInvitation)]
    [InlineData(Way.Transfer)]
    public async Task WithoutPrerequisites_NothingIsAsked_AndNothingIsDeclared(Way way)
    {
        var (_, _, _, take) = await PreparedAsync(way);

        (await take(null, Outdated)).ShouldBeSuccess().PrerequisitesDeclaration.Should().BeNull();
    }

    /// <summary>
    /// A transfer starts an enrollment with a declaration of its own, and the one it replaces keeps
    /// what was declared then, whatever the training states now (ENR-93).
    /// </summary>
    [Fact]
    public async Task ATransfer_DeclaresAnew_AndLeavesTheEarlierDeclaration()
    {
        var source = Sessions.Published(Deliveries.Onsite(2)).Session;
        var member = UserId.Generate();
        var earlier = Prerequisites.Of("None");
        var original = (await TakeAsync(source, member, Moments.Now, earlier, earlier.Reference)).ShouldBeSuccess();

        var replacement = (await TakeAsync(Alternative(source), member, Moments.Now, Stated, Stated.Reference,
            transferFrom: (source, original))).ShouldBeSuccess();

        original.PrerequisitesDeclaration!.Text.Should().Be("None");
        replacement.PrerequisitesDeclaration!.Text.Should().Be("Basic SQL");
    }

    /// <summary>
    /// A member who is refused for another reason reads that reason, not a request to confirm; an
    /// offer that is not theirs stays not found.
    /// </summary>
    [Fact]
    public async Task ARefusalThatComesFirst_IsNotHiddenByTheDeclaration()
    {
        var (session, _) = Sessions.Published(Deliveries.Onsite(2));
        var member = UserId.Generate();

        (await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), member, null, DeliveryChoice.Onsite,
                new ParticipantVerifications(false), new EnrollmentQuestions(), Moments.Now, prerequisites: Stated))
            .ShouldContainError(EnrollmentErrorCodes.UnverifiedParticipant);
        (await TakeAsync(session, member, Moments.Now, Stated, null, WaitingEntryId.Generate()))
            .ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>
    /// ENR-41. A session that would refuse the member whatever they declare says so, and asks for
    /// nothing: they would confirm a text for a seat they cannot have.
    /// </summary>
    /// <param name="closure">Why the session takes nobody new.</param>
    /// <param name="transfer">Whether the member changes sessions or enrolls.</param>
    /// <param name="code">The refusal the member reads.</param>
    [Theory]
    [InlineData(Closure.KeptForItsParticipants, false, "TrainingSession.TrainingWithdrawn")]
    [InlineData(Closure.KeptForItsParticipants, true, "TrainingSession.TrainingWithdrawn")]
    [InlineData(Closure.EnrollmentClosed, false, "TrainingSession.EnrollmentClosed")]
    [InlineData(Closure.EnrollmentClosed, true, "TrainingSession.EnrollmentClosed")]
    [InlineData(Closure.FullRoom, false, "TrainingSession.SeatsExhausted")]
    [InlineData(Closure.FullRoom, true, "TrainingSession.SeatsExhausted")]
    [InlineData(Closure.NoSuchSeat, false, "TrainingSession.SeatNotOffered")]
    [InlineData(Closure.NoSuchSeat, true, "TrainingSession.SeatNotOffered")]
    public async Task ASessionThatTakesNobodyNew_SaysWhy_AndAsksForNothing(Closure closure, bool transfer, string code)
    {
        var member = UserId.Generate();
        var source = Sessions.Published(Deliveries.Onsite(2)).Session;
        var original = (await TakeAsync(source, member, Moments.Now, null, null)).ShouldBeSuccess();
        var session = Alternative(source, closure == Closure.NoSuchSeat ? Deliveries.Remote() : null);
        var now = closure == Closure.EnrollmentClosed ? session.EnrollmentPeriod!.ClosesAt : Moments.Now;
        if (closure is Closure.KeptForItsParticipants or Closure.FullRoom)
        {
            (await TakeAsync(session, UserId.Generate(), Moments.Now, null, null)).ShouldBeSuccess();
            (await TakeAsync(session, UserId.Generate(), Moments.Now, null, null)).ShouldBeSuccess();
        }

        if (closure == Closure.KeptForItsParticipants)
        {
            TrainingSessionPlanningDomainService.WithdrawTraining(session, TrainerCalendar.OpenFor(session.TrainerId),
                TrainingWithdrawal.Reversible, now).ShouldBeSuccess();
        }

        var taken = session.Occupancy.Total;
        session.ClearDomainEvents();
        original.ClearDomainEvents();

        foreach (var confirmed in new[] { null, Outdated, Stated.Reference })
        {
            (await TakeAsync(session, member, now, Stated, confirmed, transferFrom: transfer ? (source, original) : null))
                .ShouldBeFailure().Should().ContainSingle().Which.ErrorCode.Value.Should().Be(code);
        }

        session.Occupancy.Total.Should().Be(taken);
        session.DomainEvents.Should().BeEmpty();
        source.Occupancy.Total.Should().Be(1);
        original.Status.Should().Be(EnrollmentStatus.Confirmed);
        original.DomainEvents.Should().BeEmpty();
    }

    /// <summary>
    /// ENR-41. Another class at the same time refuses the seat whatever the member declares, so it
    /// comes first. A short trip is a question they may answer, and it comes after this one.
    /// </summary>
    /// <param name="way">How the member takes the seat.</param>
    [Theory]
    [InlineData(Way.Enrollment)]
    [InlineData(Way.SeatOffer)]
    [InlineData(Way.LateInvitation)]
    [InlineData(Way.Transfer)]
    public async Task AnotherClass_IsRefusedBeforeTheDeclaration_AndAShortTripAfterIt(Way way)
    {
        var (session, _, _, take) = await PreparedAsync(way);
        var taken = session.Occupancy.Total;
        var waiting = session.WaitingEntries.Count;
        var held = session.Occurrences.Single().Schedule;
        var before = held.StartsAt.AddMinutes(-15);
        var elsewhere = Deliveries.Location("Another street");
        var sameTime = MemberAppointment.Create(held, elsewhere).ShouldBeSuccess();
        var shortTrip = MemberAppointment.Create(
            OccurrenceSchedule.Create(before.AddHours(-1), before).ShouldBeSuccess(), elsewhere).ShouldBeSuccess();

        (await take(Stated, null, sameTime)).ShouldBeFailure().Single()
            .ErrorCode.Should().Be(TrainingSessionErrorCodes.CommitmentConflict);
        (await take(Stated, null, shortTrip)).ShouldBeFailure().Single()
            .ErrorCode.Should().Be(EnrollmentErrorCodes.PrerequisitesNotConfirmed);
        (await take(Stated, Stated.Reference, shortTrip)).ShouldBeFailure().Single()
            .ErrorCode.Should().Be(TrainingSessionErrorCodes.TravelWarning);

        session.Occupancy.Total.Should().Be(taken);
        session.WaitingEntries.Should().HaveCount(waiting);
        session.DomainEvents.Should().BeEmpty();
    }

    // One session ready for one member to take a seat in, the instant they do, the enrollment they
    // replace if any, and the request itself.
    private static async Task<(TrainingSession Session, DateTimeOffset Now, Enrollment? Replaced,
        Take Take)> PreparedAsync(Way way)
    {
        var member = UserId.Generate();
        var (session, _) = Sessions.Published(Deliveries.Onsite(2));
        var now = Moments.Now;
        WaitingEntryId? offer = null;
        (TrainingSession Session, Enrollment Enrollment)? transferFrom = null;

        if (way is Way.SeatOffer or Way.LateInvitation)
        {
            var leaving = (await TakeAsync(session, UserId.Generate(), now, null, null)).ShouldBeSuccess();
            (await TakeAsync(session, UserId.Generate(), now, null, null)).ShouldBeSuccess();
            (await EnrollmentDomainService.JoinWaitingListAsync(session, member, null,
                new ParticipantVerifications(), new EnrollmentQuestions(), now)).ShouldBeSuccess();
            now = way is Way.LateInvitation ? session.EnrollmentPeriod!.ClosesAt.AddHours(1) : now;
            EnrollmentDomainService.Withdraw(session, leaving, now).ShouldBeSuccess();
            if (way is Way.LateInvitation)
            {
                session.InviteAfterClose(null, DeliveryChoice.Onsite, now).ShouldBeSuccess();
            }

            offer = session.WaitingEntries.Single(entry => entry.Member == member).Id;
        }
        else if (way is Way.Transfer)
        {
            var source = session;
            var original = (await TakeAsync(source, member, now, null, null)).ShouldBeSuccess();
            original.ClearDomainEvents();
            session = Alternative(source);
            transferFrom = (source, original);
        }

        session.ClearDomainEvents();
        return (session, now, transferFrom?.Enrollment,
            (stated, confirmed, appointment) => TakeAsync(
                session, member, now, stated, confirmed, offer, transferFrom, appointment));
    }

    private delegate Task<Result<Enrollment>> Take(
        StatedPrerequisites? stated, PrerequisitesReference? confirmed, MemberAppointment? appointment = null);

    private static TrainingSession Alternative(TrainingSession source, DeliveryConfiguration? delivery = null)
    {
        var (session, calendar) = Sessions.ReadyDraft(delivery ?? Deliveries.Onsite(2), source.TrainingId);
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        return session;
    }

    private static Task<Result<Enrollment>> TakeAsync(
        TrainingSession session,
        UserId member,
        DateTimeOffset now,
        StatedPrerequisites? stated,
        PrerequisitesReference? confirmed,
        WaitingEntryId? offer = null,
        (TrainingSession Session, Enrollment Enrollment)? transferFrom = null,
        MemberAppointment? appointment = null)
        => EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), member, null, DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), now,
            offerId: offer,
            reviewedOffer: session.LateApprovals.SingleOrDefault(item => item.OfferId == offer) is { } approval
                ? LateOfferRevision.For(session, approval) : null,
            transferFrom: transferFrom,
            appointments: appointment is null ? [] : [appointment],
            prerequisites: stated,
            confirmedPrerequisites: confirmed);
}
