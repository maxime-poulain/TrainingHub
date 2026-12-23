using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// ENR-79. The last place of a room on one date, disputed on SQL Server: the version of the host session lets
/// one commit through, whoever the other one is (ADR 0200).
/// </summary>
public sealed class MakeUpPersistenceTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private static readonly DateTimeOffset Asked = Moments.ScheduleIn(days: 31).StartsAt;

    /// <summary>A guest and a participant who comes to the room for that day want the same place.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AGuestAndASeatChange_OnlyOneTakesTheLastPlace(bool guestFirst)
    {
        var host = Host();
        Enroll(host, DeliveryChoice.Onsite);
        var remote = Enroll(host, DeliveryChoice.Remote);
        var guest = await StoreAsync(host, Asked, remote);

        await RaceAsync(host, guestFirst, scope => ConfirmAsync(scope, guest, Asked), async scope =>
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
        var first = await StoreAsync(host, Asked);
        var second = await StoreAsync(null, Asked, designated: host);

        await RaceAsync(host, true, scope => ConfirmAsync(scope, first, Asked), scope => ConfirmAsync(scope, second, Asked));
    }

    /// <summary>
    /// The member first in line accepts the reserved place just before the offer ends, a guest confirms just
    /// after: whichever commits second decided on a count that is no longer true.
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
        var guest = await StoreAsync(host, deadline.AddMinutes(-1), leaving);
        await using (var scope = database.OpenScope())
        {
            (await ConfirmAsync(scope, guest, deadline.AddTicks(-1))).ShouldBeFailure();
        }

        await RaceAsync(host, guestFirst, scope => ConfirmAsync(scope, guest, deadline), async scope =>
        {
            var session = await SessionAsync(scope, host.Id);
            var enrolledResult = await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), waiting, null,
                DeliveryChoice.Onsite, new ParticipantVerifications(), new EnrollmentQuestions(), deadline.AddTicks(-1), offerId: offer.Id);
            Get<ITrainingSessionRepository>(scope).Update(session);
            enrolledResult.Switch(Get<IEnrollmentRepository>(scope).Add, _ => { });

            return enrolledResult.Match(_ => Result.Success(), Result.Failure);
        });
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
        TrainingSession host, bool guestFirst, Func<AsyncServiceScope, Task<Result>> guest, Func<AsyncServiceScope, Task<Result>> rival)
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
        (await (guestFirst ? rival : guest)(again)).ShouldBeFailure();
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

    // One absence with a class of the host session proposed for it. The host is stored with the first of them.
    private async Task<MakeUpId> StoreAsync(
        TrainingSession? host, DateTimeOffset proposed, Enrollment? enrolled = null, TrainingSession? designated = null)
    {
        var (session, enrollment, sheet) = Missed();
        var makeUp = await RequestAsync(session, enrollment, sheet);
        var target = designated ?? host!;
        (await EnrollmentDomainService.ProposeMakeUpAsync(target, target.Occurrences.Single().Id, makeUp, enrollment, target.TrainerId,
            new EnrollmentQuestions(), proposed)).ShouldBeSuccess();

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

    private static T Get<T>(AsyncServiceScope scope) where T : notnull => scope.ServiceProvider.GetRequiredService<T>();
}
