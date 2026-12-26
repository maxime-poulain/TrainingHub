using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Moq;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Retention;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>Participant visibility and evaluation eligibility across sessions (ENR-38).</summary>
public sealed class ParticipantHistoryQueryTests
{
    /// <summary>A participant keeps the grade earned before leaving, without a conduct decision.</summary>
    [Fact]
    public async Task VoluntaryDepartureKeepsTheEarlierGradeAlone()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, _) = Sessions.PublishedOverTwoDays();
        var participant = UserId.Generate();
        var enrollment = PublishedSessions.Enroll(session, participant);
        var day = session.Occurrences.MinBy(item => item.Schedule.StartsAt)!;
        var start = day.Schedule.StartsAt;
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], start).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, Cancellations.Trainer, start).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(enrollment.Id, 8, null, [], start), session.Status).ShouldBeSuccess();
        sheet.Close(day.Schedule.EndsAt).ShouldBeSuccess();
        EnrollmentDomainService.Leave(session, enrollment, day.Schedule.EndsAt).ShouldBeSuccess();

        await using (var write = store.OpenSession())
        {
            write.TrainingSessions.Add(session);
            write.Enrollments.Add(enrollment);
            write.AttendanceSheets.Add(sheet);
            await new SchedulingUnitOfWork(write).SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var history = await read.GetAssessmentsAsync(participant, day.Schedule.EndsAt, CancellationToken.None).ToListAsync();
        history.Should().ContainSingle().Which.Evaluation!.Score.Value.Should().Be(8);
    }

    /// <summary>A cancellation freezes an earlier grade. Days interrupted or declared not given contribute nothing.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HistoryKeepsOnlyTheGradeForTheDayGiven(bool interrupted)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var participant = UserId.Generate();
        var withdrawn = PublishedSessions.Enroll(session, participant);
        EnrollmentDomainService.Withdraw(session, withdrawn, Moments.Now).ShouldBeSuccess();
        var enrollment = PublishedSessions.Enroll(session, participant);
        var sheets = session.Occurrences.OrderBy(day => day.Schedule.StartsAt)
            .Select(day => AttendanceSheet.Open(session, day.Id, [enrollment], day.Schedule.StartsAt).ShouldBeSuccess())
            .ToArray();
        var first = sheets[0];
        var second = sheets[1];
        foreach (var sheet in sheets)
        {
            var start = sheet.Schedule.StartsAt;
            sheet.RecordMark(enrollment.Id, AttendanceMark.Late, Cancellations.Trainer, start).ShouldBeSuccess();
            sheet.Evaluate(Evaluations.Of(enrollment.Id, 9, null, [], start), session.Status).ShouldBeSuccess();
        }

        first.Evaluate(Evaluations.Of(enrollment.Id, 0, "Review", [], first.Schedule.EndsAt), session.Status)
            .ShouldBeSuccess();
        first.Close(first.Schedule.EndsAt).ShouldBeSuccess();
        if (interrupted)
        {
            var cancellation = Cancellations.ByTheTrainer(second.Schedule.StartsAt.AddMinutes(10));
            TrainingSessionPlanningDomainService.Cancel(session, calendar, cancellation).ShouldBeSuccess();
            EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();
            second.Interrupt(session).ShouldBeSuccess();
        }
        else
        {
            second.DeclareNotGiven(NotGivenCause.Other, null, second.Schedule.EndsAt).ShouldBeSuccess();
            session.Complete([first.TrainingOccurrenceId, second.TrainingOccurrenceId]).ShouldBeSuccess();
        }

        await using (var write = store.OpenSession())
        {
            write.TrainingSessions.Add(session);
            write.Enrollments.AddRange(withdrawn, enrollment);
            write.AttendanceSheets.AddRange(sheets);
            await new SchedulingUnitOfWork(write).SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var history = await read.GetAssessmentsAsync(participant, second.Schedule.EndsAt, CancellationToken.None).ToListAsync();
        var grade = history.Should().ContainSingle().Which;
        grade.Evaluation!.EnrollmentId.Should().Be(enrollment.Id);
        grade.Evaluation!.Score.Value.Should().Be(0);
        grade.IsProvisional.Should().Be(!interrupted);
        var deadline = await read.GetAssessmentsAsync(participant, first.EvaluationDeadline, CancellationToken.None).ToListAsync();
        deadline.Should().ContainSingle().Which.IsProvisional.Should().BeFalse();
        var expiry = first.Schedule.EndsAt.AddMonths(12);
        (await read.GetAssessmentsAsync(participant, expiry.AddSeconds(-1), CancellationToken.None).ToListAsync())
            .Should().ContainSingle();
        (await read.GetAssessmentsAsync(participant, expiry, CancellationToken.None).ToListAsync()).Should().BeEmpty();
        var end = enrollment.CanceledAt ?? second.Schedule.EndsAt;
        (await read.FindEnrolledAsync([participant], end.AddMonths(24).AddSeconds(-1), CancellationToken.None))
            .Should().Equal(participant);
        (await read.FindEnrolledAsync([participant], end.AddMonths(24), CancellationToken.None)).Should().BeEmpty();
        read.ChangeTracker.Entries().Should().BeEmpty();
    }

    /// <summary>A hold preserves a leap-day refusal without granting an extra day of visibility.</summary>
    [Fact]
    public async Task RefusalExpiresUnderHoldAndCleanupRemovesOnlyTheMotiveOnce()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var session = PublishedSessions.Planned(TrainerCalendar.OpenFor(TrainerId.Generate()), days: 400);
        var participant = UserId.Generate();
        var enrollment = PublishedSessions.Enroll(session, participant);
        var refusedAt = new DateTimeOffset(2028, 2, 29, 10, 0, 0, TimeSpan.Zero);
        var motive = ConductMotive.Create("Other", "Private explanation").ShouldBeSuccess();
        EnrollmentDomainService.Refuse(session, enrollment, motive, refusedAt).ShouldBeSuccess();
        await using (var write = store.OpenSession())
        {
            write.TrainingSessions.Add(session);
            write.Enrollments.Add(enrollment);
            await new SchedulingUnitOfWork(write).SaveChangesAsync();
        }

        var settings = new ParticipantRetentionOptions();
        var expiry = new DateTimeOffset(2029, 2, 28, 10, 0, 0, TimeSpan.Zero);
        var before = expiry.AddTicks(-1);
        (await ReviewAsync(before)).Should().Be((1, 0));
        (await ReviewAsync(expiry)).Should().Be((1, 1));
        settings.ReportOnly = false;
        settings.HeldSessionIds = [session.Id.Value];
        (await ReviewAsync(expiry)).Should().Be((1, 0));

        await using (var read = store.OpenSession())
        {
            var history = await read.GetAssessmentsAsync(participant, before, CancellationToken.None).ToListAsync();
            var refusal = history.Should().ContainSingle().Which;
            refusal.TrainerId.Should().Be(session.TrainerId);
            refusal.TrainingId.Should().Be(session.TrainingId);
            refusal.RecordedAt.Should().Be(refusedAt);
            refusal.Refusal.Should().Be(motive);
            refusal.Evaluation.Should().BeNull();
            (await read.GetAssessmentsAsync(participant, expiry, CancellationToken.None).ToListAsync()).Should().BeEmpty();
            read.ChangeTracker.Entries().Should().BeEmpty();
            (await read.Enrollments.SingleAsync()).RefusalMotive.Should().Be(motive);
        }

        settings.HeldSessionIds = [];
        (await ReviewAsync(expiry)).Should().Be((1, 1));
        (await ReviewAsync(expiry)).Should().Be((1, 0));
        await using var after = store.OpenSession();
        var cleaned = await after.Enrollments.SingleAsync();
        cleaned.RefusalMotive.Should().BeNull();
        (await after.Enrollments.Select(row => row.RefusalMotive!.Explanation).SingleAsync()).Should().BeNull();
        cleaned.Status.Should().Be(EnrollmentStatus.Refused);
        cleaned.RefusedAt.Should().Be(refusedAt);
        cleaned.RefusalRefundDue.Should().Be(enrollment.AgreedPrice);

        async Task<(int Scanned, int Due)> ReviewAsync(DateTimeOffset now)
        {
            await using var context = store.OpenSession();
            var batch = new ParticipantRetentionBatch(context, new AttendanceSheetRepository(context),
                new EnrollmentRepository(context), new FeedbackAnswerRepository(context),
                new RemovedAnswerRepository(context), new FeedbackRightRepository(context), new SchedulingUnitOfWork(context));
            return await batch.ProcessRefusalsAsync(now, settings, await batch.RefusalIdsAsync());
        }
    }

    /// <summary>Search pages include only current accounts with retained seats, even across batches of namesakes.</summary>
    [Fact]
    public async Task SearchAndDirectHistoryLoseAnErasedParticipantBeforeCleanup()
    {
        await using var identity = new TrainingIdentityDbContext(new DbContextOptionsBuilder<TrainingIdentityDbContext>()
            .UseSqlite("DataSource=:memory:").Options);
        await identity.Database.OpenConnectionAsync();
        await identity.Database.EnsureCreatedAsync();
        var ids = Enumerable.Range(1, PageRequest.MaxPageSize + 1)
            .Select(index => new Guid(index, 0, 0, new byte[8])).ToArray();
        foreach (var id in ids)
        {
            identity.Users.Add(new IdentityUser<Guid> { Id = id });
            identity.Add(new AccountName(id, "Ada", "Lovelace"));
        }

        await identity.SaveChangesAsync();
        identity.ChangeTracker.Clear();
        var accounts = new AccountSearch(identity);
        var names = new AccountNameStore(identity);
        var participant = UserId.Create(ids[^1]);
        var (session, _) = Sessions.Published();
        var withdrawn = PublishedSessions.Enroll(session, UserId.Create(ids[0]));
        EnrollmentDomainService.Withdraw(session, withdrawn, Moments.Now).ShouldBeSuccess();
        var enrollment = PublishedSessions.Enroll(session, participant);
        var now = session.Occurrences.Single().Schedule.StartsAt;
        var sheet = AttendanceSheet.Open(session, session.OnlyOccurrenceId(), [enrollment], now).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, Cancellations.Trainer, now).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(enrollment.Id, 8, null, [], now), session.Status).ShouldBeSuccess();
        var (otherSession, _) = Sessions.Published();
        var refused = PublishedSessions.Enroll(otherSession, participant);
        var motive = ConductMotive.Create("Other", "Keep private after erasure").ShouldBeSuccess();
        EnrollmentDomainService.Refuse(otherSession, refused, motive, Moments.Now).ShouldBeSuccess();

        await using var store = await SchedulingStore.CreateAsync();
        await using (var write = store.OpenSession())
        {
            write.TrainingSessions.AddRange(session, otherSession);
            write.Enrollments.AddRange(withdrawn, enrollment, refused);
            write.AttendanceSheets.Add(sheet);
            await new SchedulingUnitOfWork(write).SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var paging = new PageRequest { Page = 2, PageSize = 1 };
        var matches = await ParticipantHistoryProjections.SearchAsync(
            " Ada ", "Lovelace", paging, accounts, now, read.FindEnrolledAsync, CancellationToken.None);
        matches.TotalCount.Should().Be(2);
        matches.Items.Should().ContainSingle().Which.ParticipantId.Should().Be(participant.Value);

        var trainers = new Mock<ITrainerAccountQuery>(MockBehavior.Strict);
        trainers.Setup(query => query.FindAccountIdsAsync(
                It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, Guid>());
        var titles = new Mock<ITrainingTitleQuery>(MockBehavior.Strict);
        titles.Setup(query => query.FindTitlesAsync(
                It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string>());
        var assessments = read.GetAssessmentsAsync(participant, now, CancellationToken.None);
        var history = await assessments.ToHistoryAsync(
            participant.Value, new PageRequest(), accounts, names, trainers.Object, titles.Object, CancellationToken.None);
        history.Items.Should().HaveCount(2);
        history.Items[1].RefusalExplanation.Should().Be(motive.Explanation);
        var entry = history.Items[0];
        entry.Author.Should().BeNull();
        entry.TrainingTitle.Should().BeNull();
        entry.Score.Should().Be(8);

        await identity.Users.Where(user => user.Id == participant.Value).ExecuteDeleteAsync();
        (await names.FindAsync(participant.Value)).Should().BeNull();
        var remaining = await ParticipantHistoryProjections.SearchAsync(
            "Ada", "Lovelace", paging, accounts, now, read.FindEnrolledAsync, CancellationToken.None);
        remaining.TotalCount.Should().Be(1);
        remaining.Items.Should().BeEmpty();
        var erased = await assessments.ToHistoryAsync(
            participant.Value, new PageRequest(), accounts, names, trainers.Object, titles.Object, CancellationToken.None);
        erased.TotalCount.Should().Be(0);
        erased.Items.Should().BeEmpty();
        trainers.Verify(query => query.FindAccountIdsAsync(
            It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
        titles.Verify(query => query.FindTitlesAsync(
            It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
        (await assessments.ToListAsync()).Should().HaveCount(2, "Scheduling still holds the grade and refusal");
    }
}
