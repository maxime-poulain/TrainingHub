using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Settlements;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackSurveyAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// What only a SQL Server can say about the attendance sheets: that a day has one sheet, that two
/// writers of one sheet do not both win, and that the settlement's questions translate (ADR 0145,
/// ADR 0149).
/// </summary>
/// <remarks>
/// The round trips and the settlement's decisions are proven over SQLite, in the unit suite beside
/// this one. SQLite translates the same LINQ differently: a subquery over the sheets inside a
/// question about the sessions, a comparison of <c>datetimeoffset</c> columns and a null JSON
/// document are each the server's own answer, so the settlement runs here once, whole.
/// </remarks>
public sealed class AttendancePersistenceTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private static readonly DateTimeOffset TheDayStarts = Moments.Now.AddDays(30);

    /// <summary>
    /// A second sheet for one day is refused by the index, as the violation the use case that opens
    /// a sheet answers by reading the first one back.
    /// </summary>
    [Fact]
    public async Task ASecondSheetForOneDay_IsRefusedAsAUniquenessViolation()
    {
        var (session, enrollment) = AnEnrolledSession();
        var day = session.OnlyOccurrenceId();
        await AddAsync(AttendanceSheet.Open(session, day, [enrollment], TheDayStarts).ShouldBeSuccess());

        var second = () => AddAsync(AttendanceSheet.Open(session, day, [enrollment], TheDayStarts).ShouldBeSuccess());

        await second.Should().ThrowAsync<UniqueConstraintViolationException>();
    }

    /// <summary>
    /// Two writers read the same sheet; the second to commit is refused on the sheet's version, and
    /// the mark the first took is the one kept.
    /// </summary>
    [Fact]
    public async Task TwoWritersOfOneSheet_TheSecondLosesTheRace()
    {
        var (session, enrollment) = AnEnrolledSession();
        var day = session.OnlyOccurrenceId();
        await AddAsync(AttendanceSheet.Open(session, day, [enrollment], TheDayStarts).ShouldBeSuccess());

        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        var readByFirst = (await first.ServiceProvider.GetRequiredService<IAttendanceSheetRepository>().GetByOccurrenceAsync(day))!;
        var readBySecond = (await second.ServiceProvider.GetRequiredService<IAttendanceSheetRepository>().GetByOccurrenceAsync(day))!;

        readByFirst.RecordMark(enrollment.Id, AttendanceMark.Present, UserId.Generate(), TheDayStarts).ShouldBeSuccess();
        await CommitAsync(first, readByFirst);
        readBySecond.RecordMark(enrollment.Id, AttendanceMark.Absent, UserId.Generate(), TheDayStarts).ShouldBeSuccess();
        var commit = () => CommitAsync(second, readBySecond);

        await commit.Should().ThrowAsync<ConcurrencyConflictException>();
        (await ReadSheetAsync(day))!.Entries.Single().Mark.Should().Be(AttendanceMark.Present);
    }

    /// <summary>A stale evaluation cannot overwrite an intervening correction of the attendance mark.</summary>
    [Fact]
    public async Task AGradeBasedOnAStaleMark_LosesTheSheetRace()
    {
        var (session, enrollment) = AnEnrolledSession();
        var day = session.OnlyOccurrenceId();
        var sheet = AttendanceSheet.Open(session, day, [enrollment], TheDayStarts).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, UserId.Generate(), TheDayStarts).ShouldBeSuccess();
        await AddAsync(sheet);

        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        var register = (await first.ServiceProvider.GetRequiredService<IAttendanceSheetRepository>().GetByOccurrenceAsync(day))!;
        var grading = (await second.ServiceProvider.GetRequiredService<IAttendanceSheetRepository>().GetByOccurrenceAsync(day))!;
        var author = UserId.Generate();
        register.RecordMark(enrollment.Id, AttendanceMark.Absent, author, TheDayStarts).ShouldBeSuccess();
        await CommitAsync(first, register);
        grading.Evaluate(Evaluations.Of(enrollment.Id, 10, null, [], TheDayStarts), session.Status).ShouldBeSuccess();
        var save = () => CommitAsync(second, grading);

        await save.Should().ThrowAsync<ConcurrencyConflictException>();
        var persisted = (await ReadSheetAsync(day))!;
        persisted.Entries.Single().Mark.Should().Be(AttendanceMark.Absent);
        persisted.Entries.Single().Corrections.Should().ContainSingle().Which.Author.Should().Be(author);
        persisted.Evaluations.Should().BeEmpty();
    }

    /// <summary>
    /// A week after its only day ended, a session nobody attested is presumed given and completed,
    /// through the three questions the settlement asks the server.
    /// </summary>
    [Fact]
    public async Task TheSettlement_PresumesADayNobodyOpened_AndCompletesItsSession_OnTheServer()
    {
        var (session, enrollment) = AnEnrolledSession();
        var day = session.Occurrences.Single();
        await using (var scope = database.OpenScope())
        {
            scope.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().Add(session);
            scope.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Add(enrollment);
            await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        }

        var presumable = day.Schedule.EndsAt + AttendanceSheet.PresumptionDelay;

        // Every sheet and session left by the other facts of this class is settled too; the
        // batch is run until nothing more is due, and only this session is looked at.
        var settled = int.MaxValue;
        while (settled > 0)
        {
            settled = await SettleAsync(presumable);
        }

        var sheet = (await ReadSheetAsync(day.Id))!;
        sheet.Outcome!.Kind.Should().Be(OccurrenceOutcome.PresumedGivenName);
        sheet.Entries.Should().ContainSingle().Which.EnrollmentId.Should().Be(enrollment.Id);
        await using var reader = database.OpenScope();
        (await reader.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().GetByIdAsync(session.Id))!
            .Status.Should().Be(TrainingSessionStatus.Completed);
    }

    /// <summary>Two decisions on the same enrollment version leave one author, cutoff and entitlement.</summary>
    [Fact]
    public async Task ConcurrentExclusions_OnlyOneDecisionAndAmountSurvive()
    {
        var (session, enrollment) = AnEnrolledSession();
        await using (var setup = database.OpenScope())
        {
            setup.ServiceProvider.GetRequiredService<ITrainingSessionRepository>().Add(session);
            setup.ServiceProvider.GetRequiredService<IEnrollmentRepository>().Add(enrollment);
            await setup.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        }

        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        var firstRepository = first.ServiceProvider.GetRequiredService<IEnrollmentRepository>();
        var secondRepository = second.ServiceProvider.GetRequiredService<IEnrollmentRepository>();
        var earlier = (await firstRepository.GetByIdAsync(enrollment.Id))!;
        var later = (await secondRepository.GetByIdAsync(enrollment.Id))!;
        var author = UserId.Generate();
        var motive = ExclusionMotive.Create("PhysicalAssault", "The justified decision").ShouldBeSuccess();
        EnrollmentDomainService.Exclude(session, earlier, author, session.TrainerId, false, motive,
            TheDayStarts.AddHours(1)).ShouldBeSuccess();
        EnrollmentDomainService.Exclude(session, later, UserId.Generate(), null, true, motive,
            TheDayStarts.AddHours(2)).ShouldBeSuccess();

        firstRepository.Update(earlier);
        secondRepository.Update(later);
        await first.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        var save = () => second.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
        await save.Should().ThrowAsync<ConcurrencyConflictException>();

        await using var read = database.OpenScope();
        var stored = (await read.ServiceProvider.GetRequiredService<IEnrollmentRepository>().GetByIdAsync(enrollment.Id))!;
        stored.ExcludedBy.Should().Be(author);
        stored.ExcludedAt.Should().Be(TheDayStarts.AddHours(1));
        var amounts = await read.ServiceProvider.GetRequiredService<IExclusionRefundQuery>()
            .GetByEnrollmentIdsAsync([enrollment.Id.Value]);
        amounts.Should().ContainSingle();
        amounts[enrollment.Id.Value].Should().Be(363m);
    }

    private static (TrainingSession Session, Enrollment Enrollment) AnEnrolledSession()
    {
        var (session, _) = Sessions.Published();
        var enrollment = EnrollmentDomainService.EnrollAsync(
                session,
                EnrollmentId.Generate(),
                UserId.Generate(),
                null,
                DeliveryChoice.Onsite,
                new ParticipantVerifications(),
                new EnrollmentQuestions(),
                Moments.Now)
            .GetAwaiter().GetResult()
            .ShouldBeSuccess();

        return (session, enrollment);
    }

    private async Task<int> SettleAsync(DateTimeOffset now)
    {
        await using var scope = database.OpenScope();
        var services = scope.ServiceProvider;

        return await new AttendanceSettlement(
                services.GetRequiredService<ITrainingSessionRepository>(),
                services.GetRequiredService<IEnrollmentRepository>(),
                services.GetRequiredService<IAttendanceSheetRepository>(),
                services.GetRequiredService<IFeedbackSurveyRepository>(),
                services.GetRequiredService<IMakeUpRepository>(),
                services.GetRequiredService<ISchedulingUnitOfWork>(),
                new FixedClock(now))
            .SettleDueAsync(batchSize: 50);
    }

    private async Task AddAsync(AttendanceSheet sheet)
    {
        await using var scope = database.OpenScope();
        scope.ServiceProvider.GetRequiredService<IAttendanceSheetRepository>().Add(sheet);
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
    }

    private static async Task CommitAsync(AsyncServiceScope scope, AttendanceSheet sheet)
    {
        scope.ServiceProvider.GetRequiredService<IAttendanceSheetRepository>().Update(sheet);
        await scope.ServiceProvider.GetRequiredService<ISchedulingUnitOfWork>().SaveChangesAsync();
    }

    private async Task<AttendanceSheet?> ReadSheetAsync(TrainingOccurrenceId day)
    {
        await using var scope = database.OpenScope();

        return await scope.ServiceProvider.GetRequiredService<IAttendanceSheetRepository>().GetByOccurrenceAsync(day);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>A decision racing with a trainer change cannot overwrite it or close the request.</summary>
    [Fact]
    public async Task AttendanceReview_LosingTheSheetRacePreservesThePendingRequest()
    {
        var (session, enrollment) = AnEnrolledSession();
        var day = session.OnlyOccurrenceId();
        var sheet = AttendanceSheet.Open(session, day, [enrollment], TheDayStarts).ShouldBeSuccess();
        var now = sheet.Schedule.EndsAt;
        sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, UserId.Generate(), TheDayStarts).ShouldBeSuccess();
        sheet.RequestAttendanceReview(enrollment, enrollment.Participant, AttendanceMark.Present, false, now)
            .ShouldBeSuccess();
        await AddAsync(sheet);

        await using var first = database.OpenScope();
        await using var second = database.OpenScope();
        var register = (await first.ServiceProvider.GetRequiredService<IAttendanceSheetRepository>().GetByOccurrenceAsync(day))!;
        var review = (await second.ServiceProvider.GetRequiredService<IAttendanceSheetRepository>().GetByOccurrenceAsync(day))!;
        var reason = AttendanceCorrectionReason.Create("Signed register").ShouldBeSuccess();
        review.DecideAttendanceReview(enrollment.Id, ReviewedMark.Create("Absent", 0).ShouldBeSuccess(), now, false, true, reason,
            UserId.Generate(), now).ShouldBeSuccess();
        register.RecordMark(enrollment.Id, AttendanceMark.Late, UserId.Generate(), now).ShouldBeSuccess();
        await CommitAsync(first, register);
        var save = () => CommitAsync(second, review);
        await save.Should().ThrowAsync<ConcurrencyConflictException>();

        var persisted = (await ReadSheetAsync(day))!;
        persisted.Entries.Single().Mark.Should().Be(AttendanceMark.Late);
        persisted.Reviews.Single().Accepted.Should().BeNull();
    }
}
