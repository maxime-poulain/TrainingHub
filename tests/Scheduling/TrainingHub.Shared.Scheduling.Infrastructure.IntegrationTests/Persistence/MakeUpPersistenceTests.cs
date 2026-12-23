using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Settlements;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// ENR-79, ENR-100. The last place of a room on one date, disputed on SQL Server from the proposal that holds it: the
/// version of the host session lets one commit through, whoever the other one is (ADR 0200, ADR 0211).
/// </summary>
public sealed class MakeUpPersistenceTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private static readonly DateTimeOffset Asked = Moments.ScheduleIn(days: 31).StartsAt;
    private static readonly DateTimeOffset Deadline = Asked + MakeUp.ConfirmationDelay;

    /// <summary>A guest and a participant who comes to the room for that day want the same place.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGuestAndASeatChange_OnlyOneTakesTheLastPlace(bool guestFirst)
    {
        var host = Host();
        Enroll(host, DeliveryChoice.Onsite);
        var remote = Enroll(host, DeliveryChoice.Remote);
        var guest = await StoreAsync(host, remote);

        await RaceAsync(host, guestFirst, scope => ProposeAsync(scope, guest, host.Id, Asked), async scope =>
        {
            var session = await SessionAsync(scope, host.Id);
            var enrollment = (await Get<IEnrollmentRepository>(scope).GetByIdAsync(remote.Id))!;
            var changeResult = EnrollmentDomainService.ChangeSeat(
                session, enrollment, session.Occurrences.Single().Id, DeliveryChoice.Onsite, Asked);
            Get<ITrainingSessionRepository>(scope).Update(session);
            Get<IEnrollmentRepository>(scope).Update(enrollment);

            return changeResult;
        });
    }

    /// <summary>Two guests want the same place.</summary>
    [Fact]
    public async Task TwoGuests_OnlyOneTakesTheLastPlace()
    {
        var host = Host();
        Enroll(host, DeliveryChoice.Onsite);
        var first = await StoreAsync(host);
        var second = await StoreAsync(null);

        await RaceAsync(host, true, scope => ProposeAsync(scope, first, host.Id, Asked), scope => ProposeAsync(scope, second, host.Id, Asked),
            rivalIsAGuest: true);
    }

    /// <summary>
    /// The member first in line accepts the reserved place just before the offer ends, a trainer proposes it to a guest
    /// just after: whichever commits second decided on a count that is no longer true.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGuestAndAWaitingOffer_OnlyOneTakesTheLastPlace(bool guestFirst)
    {
        var host = Host();
        Enroll(host, DeliveryChoice.Onsite);
        var leaving = Enroll(host, DeliveryChoice.Onsite);
        var waiting = UserId.Generate();
        (await EnrollmentDomainService.JoinWaitingListAsync(
            host, waiting, null, new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        EnrollmentDomainService.Withdraw(host, leaving, Asked).ShouldBeSuccess();
        var offer = host.WaitingEntries.Single();
        var deadline = offer.ExpiresAt!.Value;
        var guest = await StoreAsync(host, leaving);
        await using (var scope = database.OpenScope())
        {
            (await ProposeAsync(scope, guest, host.Id, deadline.AddTicks(-1))).ShouldBeSuccess();
            (await Get<IMakeUpRepository>(scope).GetByIdAsync(guest))!.Seat.Should().Be(DeliveryChoice.Remote, "the place is reserved");
        }

        await RaceAsync(host, guestFirst, scope => ProposeAsync(scope, guest, host.Id, deadline), async scope =>
        {
            var session = await SessionAsync(scope, host.Id);
            var enrolledResult = await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), waiting, null,
                DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), deadline.AddTicks(-1), offerId: offer.Id);
            Get<ITrainingSessionRepository>(scope).Update(session);
            enrolledResult.Switch(Get<IEnrollmentRepository>(scope).Add, _ => { });

            return enrolledResult.Match(_ => Result.Success(), Result.Failure);
        });
    }

    /// <summary>
    /// The participant confirms just before the deadline, the settlement gives the place back just after. One of them
    /// commits, and the next poll leaves what it finds as it is.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AConfirmationAndTheSettlement_OnlyOneDecides(bool confirmationFirst)
    {
        var host = Host();
        Enroll(host, DeliveryChoice.Onsite);
        var guest = await StoreAsync(host);
        await using (var proposing = database.OpenScope())
        {
            (await ProposeAsync(proposing, guest, host.Id, Asked)).ShouldBeSuccess();
            await Get<ISchedulingUnitOfWork>(proposing).SaveChangesAsync();
        }

        await using var member = database.OpenScope();
        await using var worker = database.OpenScope();
        (await ConfirmAsync(member, guest, Deadline.AddTicks(-1))).ShouldBeSuccess();
        await LapseAsync(worker, guest);
        var (winner, loser) = confirmationFirst ? (member, worker) : (worker, member);

        await Get<ISchedulingUnitOfWork>(winner).SaveChangesAsync();
        var late = () => Get<ISchedulingUnitOfWork>(loser).SaveChangesAsync();
        await late.Should().ThrowAsync<ConcurrencyConflictException>();

        await using (var nextPoll = database.OpenScope())
        {
            var settlement = new MakeUpSettlement(Get<IMakeUpRepository>(nextPoll), Get<ITrainingSessionRepository>(nextPoll),
                Get<ISchedulingUnitOfWork>(nextPoll), new ClockAt(Deadline.AddMinutes(1)));
            (await settlement.FindDueAsync()).Should().NotContain(host.Id);
            await settlement.SettleAsync(host.Id);
        }

        await using var again = database.OpenScope();
        var makeUp = (await Get<IMakeUpRepository>(again).GetByIdAsync(guest))!;
        makeUp.Status.Should().Be(confirmationFirst ? MakeUpStatus.Booked : MakeUpStatus.Requested);
        makeUp.SpentProposals.Count.Should().Be(confirmationFirst ? 0 : 1);
        var occupancy = (await SessionAsync(again, host.Id)).Occurrences.Single().Occupancy;
        (occupancy.Onsite, occupancy.OnsiteGuests).Should().Be(confirmationFirst ? (2, 1) : (1, 0));
    }

    /// <summary>
    /// The participant enrolls in the session that holds a place for them and answers the proposal at the same moment.
    /// One of them commits, and the place is counted once whichever it is.
    /// </summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task AnEnrollmentAndTheirAnswer_OnlyOneDecides(bool enrollmentFirst, bool confirms)
    {
        var host = Host();
        Enroll(host, DeliveryChoice.Onsite);
        var guest = await StoreAsync(host);
        await using (var proposing = database.OpenScope())
        {
            (await ProposeAsync(proposing, guest, host.Id, Asked)).ShouldBeSuccess();
            await Get<ISchedulingUnitOfWork>(proposing).SaveChangesAsync();
        }

        await using var enrolling = database.OpenScope();
        await using var answering = database.OpenScope();
        (await EnrollThemAsync(enrolling, guest, host.Id)).ShouldBeSuccess();
        (confirms ? await ConfirmAsync(answering, guest, Asked) : await CancelAsync(answering, guest)).ShouldBeSuccess();
        var (winner, loser) = enrollmentFirst ? (enrolling, answering) : (answering, enrolling);

        await Get<ISchedulingUnitOfWork>(winner).SaveChangesAsync();
        var late = () => Get<ISchedulingUnitOfWork>(loser).SaveChangesAsync();
        await late.Should().ThrowAsync<ConcurrencyConflictException>();

        await using var again = database.OpenScope();
        var makeUp = (await Get<IMakeUpRepository>(again).GetByIdAsync(guest))!;
        makeUp.Status.Should().Be(enrollmentFirst ? MakeUpStatus.Requested : confirms ? MakeUpStatus.Booked : MakeUpStatus.Canceled);
        makeUp.SpentProposals.Count.Should().Be(enrollmentFirst || confirms ? 0 : 1);
        var stored = await SessionAsync(again, host.Id);
        stored.Occupancy.Onsite.Should().Be(enrollmentFirst ? 2 : 1);
        var places = stored.Occurrences.Single().Occupancy;
        (places.Onsite, places.OnsiteGuests).Should().Be(enrollmentFirst ? (2, 0) : confirms ? (2, 1) : (1, 0));
    }

    /// <summary>Two hosts poll at the same moment. The place is given back, and the proposal counted, once.</summary>
    [Fact]
    public async Task TwoSettlements_GiveThePlaceBackOnce()
    {
        var host = Host();
        Enroll(host, DeliveryChoice.Onsite);
        var guest = await StoreAsync(host);
        await using (var proposing = database.OpenScope())
        {
            (await ProposeAsync(proposing, guest, host.Id, Asked)).ShouldBeSuccess();
            await Get<ISchedulingUnitOfWork>(proposing).SaveChangesAsync();
        }

        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        await LapseAsync(first, guest);
        await LapseAsync(second, guest);

        await Get<ISchedulingUnitOfWork>(first).SaveChangesAsync();
        var late = () => Get<ISchedulingUnitOfWork>(second).SaveChangesAsync();
        await late.Should().ThrowAsync<ConcurrencyConflictException>();

        await using var again = database.OpenScope();
        (await Get<IMakeUpRepository>(again).GetByIdAsync(guest))!.SpentProposals.Count.Should().Be(1);
        (await SessionAsync(again, host.Id)).Occurrences.Single().Occupancy.Onsite.Should().Be(1);
    }

    /// <summary>Two requests for one absence both read that nothing is open. The index stores one.</summary>
    [Fact]
    public async Task TwoRequestsForOneAbsence_OnlyOneIsStored()
    {
        var (session, enrollment, sheet) = Missed();
        await using (var scope = database.OpenScope())
        {
            Get<ITrainingSessionRepository>(scope).Add(session);
            Get<IEnrollmentRepository>(scope).Add(enrollment);
            Get<IAttendanceSheetRepository>(scope).Add(sheet);
            await Get<ISchedulingUnitOfWork>(scope).SaveChangesAsync();
        }

        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        foreach (var scope in new[] { first, second })
        {
            Get<IMakeUpRepository>(scope).Add(await RequestAsync(session, enrollment, sheet));
        }

        await Get<ISchedulingUnitOfWork>(first).SaveChangesAsync();
        var late = () => Get<ISchedulingUnitOfWork>(second).SaveChangesAsync();

        await late.Should().ThrowAsync<UniqueConstraintViolationException>();
    }

    // Both decide on what they read before either commits.
    private async Task RaceAsync(
        TrainingSession host, bool guestFirst, Func<AsyncServiceScope, Task<Result>> guest, Func<AsyncServiceScope, Task<Result>> rival,
        bool rivalIsAGuest = false)
    {
        await using var guestScope = database.OpenScope();
        await using var rivalScope = database.OpenScope();
        (await guest(guestScope)).ShouldBeSuccess();
        (await rival(rivalScope)).ShouldBeSuccess();
        var (winner, loser) = guestFirst ? (guestScope, rivalScope) : (rivalScope, guestScope);

        await Get<ISchedulingUnitOfWork>(winner).SaveChangesAsync();
        var late = () => Get<ISchedulingUnitOfWork>(loser).SaveChangesAsync();
        await late.Should().ThrowAsync<ConcurrencyConflictException>();

        await using var again = database.OpenScope();
        (await SessionAsync(again, host.Id)).Occurrences.Single().Occupancy.Onsite.Should().Be(2, "the room has two seats");

        // The other one reads again, and finds the room full. A guest is then offered a remote seat (ENR-102).
        (await (guestFirst ? rival : guest)(again)).Match(() => true, _ => false).Should().Be(!guestFirst || rivalIsAGuest);
        (await SessionAsync(again, host.Id)).Occurrences.Single().Occupancy.Onsite.Should().Be(2);
    }

    private static async Task<Result> ProposeAsync(AsyncServiceScope scope, MakeUpId id, TrainingSessionId hostId, DateTimeOffset now)
    {
        var makeUp = (await Get<IMakeUpRepository>(scope).GetByIdAsync(id))!;
        var enrollment = (await Get<IEnrollmentRepository>(scope).GetByIdAsync(makeUp.EnrollmentId))!;
        var host = await SessionAsync(scope, hostId);
        var result = await EnrollmentDomainService.ProposeMakeUpAsync(
            host, host.Occurrences.Single().Id, makeUp, enrollment, host.TrainerId, new EnrollmentQuestions(), now);
        Get<IMakeUpRepository>(scope).Update(makeUp);
        Get<ITrainingSessionRepository>(scope).Update(host);

        return result;
    }

    // What the settlement does, before it commits.
    private static async Task LapseAsync(AsyncServiceScope scope, MakeUpId id)
    {
        var makeUp = (await Get<IMakeUpRepository>(scope).GetByIdAsync(id))!;
        var host = await SessionAsync(scope, makeUp.Host!.TrainingSessionId);
        EnrollmentDomainService.LapseMakeUp(host, makeUp, Deadline).ShouldBeSuccess();
        Get<IMakeUpRepository>(scope).Update(makeUp);
        Get<ITrainingSessionRepository>(scope).Update(host);
    }

    private static async Task<Result> EnrollThemAsync(AsyncServiceScope scope, MakeUpId id, TrainingSessionId hostId)
    {
        var makeUps = Get<IMakeUpRepository>(scope);
        var absent = (await Get<IEnrollmentRepository>(scope).GetByIdAsync((await makeUps.GetByIdAsync(id))!.EnrollmentId))!;
        var proposals = await makeUps.GetProposedToAsync(absent.Participant, hostId);
        var host = await SessionAsync(scope, hostId);
        var enrolledResult = await EnrollmentDomainService.EnrollAsync(host, EnrollmentId.Generate(), absent.Participant, null,
            DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), Asked, proposals: proposals);
        Get<ITrainingSessionRepository>(scope).Update(host);
        proposals.Should().ContainSingle().Which.Id.Should().Be(id);
        makeUps.Update(proposals.Single());
        enrolledResult.Switch(Get<IEnrollmentRepository>(scope).Add, _ => { });

        return enrolledResult.Match(_ => Result.Success(), Result.Failure);
    }

    private static async Task<Result> CancelAsync(AsyncServiceScope scope, MakeUpId id)
    {
        var makeUp = (await Get<IMakeUpRepository>(scope).GetByIdAsync(id))!;
        var host = await SessionAsync(scope, makeUp.Host!.TrainingSessionId);
        var result = EnrollmentDomainService.CancelMakeUp(host, makeUp, Asked);
        Get<IMakeUpRepository>(scope).Update(makeUp);
        Get<ITrainingSessionRepository>(scope).Update(host);

        return result;
    }

    private static async Task<Result> ConfirmAsync(AsyncServiceScope scope, MakeUpId id, DateTimeOffset now)
    {
        var makeUp = (await Get<IMakeUpRepository>(scope).GetByIdAsync(id))!;
        var enrollment = (await Get<IEnrollmentRepository>(scope).GetByIdAsync(makeUp.EnrollmentId))!;
        var host = await SessionAsync(scope, makeUp.Host!.TrainingSessionId);
        var result = await EnrollmentDomainService.ConfirmMakeUpAsync(host, makeUp, enrollment, [makeUp], [],
            makeUp.Host.StartsAt, DeliveryChoice.Onsite, [], null, new EnrollmentQuestions(), now);
        Get<IMakeUpRepository>(scope).Update(makeUp);
        Get<ITrainingSessionRepository>(scope).Update(host);

        return result;
    }

    // One absence whose request awaits the trainer. The host is stored with the first of them.
    private async Task<MakeUpId> StoreAsync(TrainingSession? host, Enrollment? enrolled = null)
    {
        var (session, enrollment, sheet) = Missed();
        var makeUp = await RequestAsync(session, enrollment, sheet);

        await using var scope = database.OpenScope();
        var sessions = Get<ITrainingSessionRepository>(scope);
        var enrollments = Get<IEnrollmentRepository>(scope);
        sessions.Add(session);
        enrollments.Add(enrollment);
        Get<IAttendanceSheetRepository>(scope).Add(sheet);
        Get<IMakeUpRepository>(scope).Add(makeUp);
        if (host is not null)
        {
            sessions.Add(host);
        }

        if (enrolled is not null)
        {
            enrollments.Add(enrolled);
        }

        await Get<ISchedulingUnitOfWork>(scope).SaveChangesAsync();

        return makeUp.Id;
    }

    private static async Task<MakeUp> RequestAsync(TrainingSession session, Enrollment enrollment, AttendanceSheet sheet)
        => (await EnrollmentDomainService.RequestMakeUpAsync(
            MakeUpId.Generate(), session, enrollment, sheet, [], [], null, new EnrollmentQuestions(), Asked)).ShouldBeSuccess();

    private static readonly TrainingId Training = TrainingId.Create(Guid.CreateVersion7());

    private static (TrainingSession Session, Enrollment Enrollment, AttendanceSheet Sheet) Missed()
    {
        var planned = Sessions.ReadyDraft(Deliveries.Hybrid(), Training, Moments.ScheduleIn(days: 30));
        planned.Session.PublishOnOffer(planned.Calendar, Moments.Now).ShouldBeSuccess();
        var enrollment = Enroll(planned.Session, DeliveryChoice.Onsite);
        var day = planned.Session.Occurrences.Single();
        enrollment.ChangeAbsence(planned.Session, day.Id, enrollment.Participant, false, Moments.Now).ShouldBeSuccess();
        var sheet = AttendanceSheet.Open(planned.Session, day.Id, [enrollment], day.Schedule.StartsAt).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, UserId.Generate(), day.Schedule.StartsAt).ShouldBeSuccess();
        sheet.Close(day.Schedule.EndsAt).ShouldBeSuccess();

        return (planned.Session, enrollment, sheet);
    }

    // Two seats in the room, and enrollment open until the eve of the class, so that offers can still be accepted.
    private static TrainingSession Host()
    {
        var day = Moments.ScheduleIn(days: 36);
        var host = Sessions.ReadyDraft(Deliveries.Hybrid(onsiteSeats: 2), Training, day);
        host.Session.ChangeEnrollmentPeriod(
            EnrollmentPeriod.Create(Moments.Now.AddDays(-7), day.StartsAt.AddDays(-1)).ShouldBeSuccess(), Moments.Now).ShouldBeSuccess();
        host.Session.PublishOnOffer(host.Calendar, Moments.Now).ShouldBeSuccess();

        return host.Session;
    }

    private static Enrollment Enroll(TrainingSession session, DeliveryChoice seat)
        => EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), UserId.Generate(), null, seat,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now).GetAwaiter().GetResult().ShouldBeSuccess();

    private static async Task<TrainingSession> SessionAsync(AsyncServiceScope scope, TrainingSessionId id)
        => (await Get<ITrainingSessionRepository>(scope).GetByIdAsync(id))!;

    private sealed class ClockAt(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static T Get<T>(AsyncServiceScope scope) where T : notnull => scope.ServiceProvider.GetRequiredService<T>();
}
