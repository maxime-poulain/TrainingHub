using System.Data.Common;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Retention;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Retention;

/// <summary>
/// The nightly review as a host runs it: on its own clock, in scopes it opens, and judged on what
/// the store holds afterwards and on what it logged (RET-04, RET-05, ADR 0170, ADR 0184).
/// </summary>
public sealed class ParticipantRetentionWorkerTests : IAsyncLifetime
{
    // More than 24 months and 31 days after every occurrence and refusal below, one hour before the default hour.
    private static readonly DateTimeOffset LongAfter = new(2029, 6, 1, 1, 0, 0, TimeSpan.Zero);

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly CapturedLog<ParticipantRetentionWorker> _log = new();
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>The first pass waits for the configured hour in UTC, today or tomorrow.</summary>
    [Theory]
    [InlineData(2, 1, 1)]
    [InlineData(2, 2, 24)]
    [InlineData(2, 3, 23)]
    [InlineData(5, 1, 4)]
    public async Task TheFirstPass_WaitsForTheConfiguredUtcHour(int hourUtc, int startHour, int hoursToWait)
    {
        var clock = new ManualClock(new DateTimeOffset(2029, 6, 1, startHour, 0, 0, TimeSpan.Zero));
        await using var services = Services();
        using var worker = Worker(services, new ParticipantRetentionOptions { HourUtc = hourUtc }, clock);

        await worker.StartAsync(CancellationToken.None);

        (await clock.NextDelayAsync()).Should().Be(TimeSpan.FromHours(hoursToWait));
        await worker.StopAsync(CancellationToken.None);
        _log.Lines.Should().BeEmpty();
    }

    /// <summary>Nothing runs a minute early. At the hour one pass runs, then the worker waits a day.</summary>
    [Fact]
    public async Task APass_RunsAtTheHourAndTheNextWaitsADay()
    {
        await StoreAnEvaluatedSheetAsync();
        var clock = new ManualClock(LongAfter);
        await using var services = Services();
        using var worker = Worker(services, new ParticipantRetentionOptions(), clock);
        await worker.StartAsync(CancellationToken.None);
        (await clock.NextDelayAsync()).Should().Be(TimeSpan.FromHours(1));

        clock.Advance(TimeSpan.FromMinutes(59));
        _log.Lines.Should().BeEmpty();
        clock.Advance(TimeSpan.FromMinutes(1));

        (await clock.NextDelayAsync()).Should().Be(TimeSpan.FromDays(1));
        await worker.StopAsync(CancellationToken.None);
        _log.Single("DueSheets").Should().Be(1);
        _log.Single("RetainedEnrollments").Should().Be(1);
    }

    /// <summary>Without configuration the worker only counts, and every detail stays in place.</summary>
    [Fact]
    public async Task ReportOnly_IsTheDefaultAndRemovesNothing()
    {
        var (_, _, day) = await StoreAnEvaluatedSheetAsync();
        var refused = await StoreARefusalAsync();

        await RunOnePassAsync(new ParticipantRetentionOptions());

        var sheet = await ReadSheetAsync(day);
        sheet.Evaluations.Should().ContainSingle();
        sheet.Entries.Single().Observations.Should().ContainSingle();
        (await ReadEnrollmentAsync(refused.Id)).RefusalMotive.Should().Be(refused.RefusalMotive);
        _log.All("ReportOnly").Should().Equal(true, true);
        _log.Single("DueSheets").Should().Be(1);
        _log.Single("DueMotives").Should().Be(1);
    }

    /// <summary>A hold blocks unlinking until the first cleanup after release.</summary>
    [Fact]
    public async Task AHoldDelaysUnlinkingAndAnotherPassKeepsTheSameKey()
    {
        var (session, enrollment, _) = await StoreAnEvaluatedSheetAsync();
        await RunOnePassAsync(new ParticipantRetentionOptions { ReportOnly = false, HeldSessionIds = [session.Id.Value] });
        (await ReadEnrollmentAsync(enrollment.Id)).Participant.Should().Be(enrollment.Participant);
        await RunOnePassAsync(new ParticipantRetentionOptions { ReportOnly = false });
        var unlinked = await ReadEnrollmentAsync(enrollment.Id);
        unlinked.Participant.Should().NotBe(enrollment.Participant);
        await RunOnePassAsync(new ParticipantRetentionOptions { ReportOnly = false });
        (await ReadEnrollmentAsync(enrollment.Id)).Participant.Should().Be(unlinked.Participant);
    }

    /// <summary>Small batches still reach every sheet and every refusal in one pass.</summary>
    [Fact]
    public async Task Cleanup_ReachesEveryPageWhenThereIsMoreThanOneBatch()
    {
        var days = new List<TrainingOccurrenceId>();
        for (var index = 0; index < 3; index++)
        {
            days.Add((await StoreAnEvaluatedSheetAsync()).Day);
        }

        var refusals = new[] { await StoreARefusalAsync(), await StoreARefusalAsync() };

        await RunOnePassAsync(new ParticipantRetentionOptions { BatchSize = 1, ReportOnly = false });

        foreach (var day in days)
        {
            var sheet = await ReadSheetAsync(day);
            sheet.Entries.Should().BeEmpty();
            sheet.Evaluations.Should().BeEmpty();
        }

        foreach (var refusal in refusals)
        {
            (await ReadEnrollmentAsync(refusal.Id)).RefusalMotive.Should().BeNull();
        }

        _log.Single("Sheets").Should().Be(3);
        _log.Single("DueSheets").Should().Be(3);
        _log.Single("Refusals").Should().Be(2);
        _log.Single("DueMotives").Should().Be(2);
        _log.Lines.Should().NotContain(line => line.Level >= LogLevel.Warning);
    }

    /// <summary>
    /// The nightly count names nobody: one total of retained enrollments and one of enrollments with no
    /// known end, kept apart for review, and no identifier, name or amount anywhere in the log.
    /// </summary>
    [Fact]
    public async Task TheNightlyCount_ReportsAnonymousTotalsOnly()
    {
        var (session, enrollment, day) = await StoreAnEvaluatedSheetAsync();
        var refused = await StoreARefusalAsync();
        var undated = PublishedSessions.Enroll(Sessions.Published().Session, UserId.Generate());
        await using (var context = _store.OpenSession())
        {
            new EnrollmentRepository(context).Add(undated);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await RunOnePassAsync(new ParticipantRetentionOptions());

        _log.Single("RetainedEnrollments").Should().Be(2);
        _log.Single("UndatedEnrollments").Should().Be(1);
        var identifiers = new[]
        {
            session.Id.Value, session.TrainingId.Value, session.TrainerId.Value, day.Value, enrollment.Id.Value,
            enrollment.Participant.Value, refused.Id.Value, refused.Participant.Value, refused.TrainingSessionId.Value,
            undated.Id.Value, undated.Participant.Value, undated.TrainingSessionId.Value,
        };
        Written().Should().NotContain(text => identifiers.Any(id => text.Contains(id.ToString(), StringComparison.OrdinalIgnoreCase)));
        Written().Should().NotContain(text => text.Contains(enrollment.AgreedPrice.AmountExcludingVat.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
        _log.Lines.Should().OnlyContain(line => line.Exception == null);
    }

    /// <summary>
    /// A sheet the store cannot read holds back that sheet alone. Its page-mates are retried one at a
    /// time and cleaned, the later pages, the refusal motives and the nightly count still run, and the
    /// failure is logged by step, position and type without the stored document.
    /// </summary>
    [Fact]
    public async Task AnUnreadableSheet_HoldsBackOnlyItself()
    {
        var healthy = new List<TrainingOccurrenceId>();
        for (var index = 0; index < 3; index++)
        {
            healthy.Add((await StoreAnEvaluatedSheetAsync()).Day);
        }

        await StoreAnEvaluatedSheetAsync(close: false);
        var refused = await StoreARefusalAsync();
        const string Payload = "Confidential outcome text";
        var unreadable = $$"""{"Kind":"Unknown","RecordedAt":"2027-03-31T12:00:00+00:00","Cause":null,"Note":"{{Payload}}"}""";

        // The lowest identifier, so the unreadable sheet shares the first page and every other sheet follows it.
        const string First = "00000000-0000-0000-0000-000000000001";
        await _store.ExecuteAsync($"UPDATE [AttendanceSheet] SET [Id] = {First}, [Outcome] = {unreadable} WHERE [Outcome] IS NULL");

        await RunOnePassAsync(new ParticipantRetentionOptions { BatchSize = 2, ReportOnly = false });

        foreach (var day in healthy)
        {
            (await ReadSheetAsync(day)).Entries.Should().BeEmpty();
        }

        (await ReadEnrollmentAsync(refused.Id)).RefusalMotive.Should().BeNull();
        _log.Single("RetainedEnrollments").Should().Be(5);
        _log.Single("Sheets").Should().Be(3);
        _log.Single("SkippedSheets").Should().Be(1);
        _log.Single("SkippedRefusals").Should().Be(0);
        var failure = _log.Lines.Should().ContainSingle(line => line.Level == LogLevel.Error).Which;
        failure.Exception.Should().BeNull();
        _log.Single("Step").Should().Be("a sheet");
        _log.Single("Position").Should().Be(0);
        _log.Single("FailureType").Should().Be(nameof(InvalidOperationException));
        Written().Should().NotContain(text => text.Contains(Payload, StringComparison.Ordinal));
    }

    /// <summary>
    /// A chunk that times out is retried row by row. A row that times out again is logged by step,
    /// position and type and waits for the next pass, while the rest of the review goes on.
    /// </summary>
    [Fact]
    public async Task ASheetThatTimesOut_WhileTheHostRuns_WaitsForTheNextPassAlone()
    {
        var days = new[] { (await StoreAnEvaluatedSheetAsync()).Day, (await StoreAnEvaluatedSheetAsync()).Day };
        var refused = await StoreARefusalAsync();

        // The first query reads the sheet keys, the second the chunk of two and the third its first row.
        var queries = new EachQuery((query, _) => query is 2 or 3 ? throw TimedOut() : Task.CompletedTask);
        var clock = new ManualClock(LongAfter);
        await using var services = Services(queries);
        using var worker = Worker(services, new ParticipantRetentionOptions { BatchSize = 2, ReportOnly = false }, clock);
        await worker.StartAsync(CancellationToken.None);

        var untilTheNext = await FinishAPassAsync(clock, await clock.NextDelayAsync());

        var failure = _log.Lines.Should().ContainSingle(line => line.Level == LogLevel.Error).Which;
        failure.Message.Should().Be("Participant retention skipped a sheet at position 0 after TaskCanceledException.");
        failure.Exception.Should().BeNull();
        _log.Single("Sheets").Should().Be(1);
        _log.Single("SkippedSheets").Should().Be(1);
        _log.Single("RetainedEnrollments").Should().Be(3);
        (await ReadEnrollmentAsync(refused.Id)).RefusalMotive.Should().BeNull();

        await FinishAPassAsync(clock, untilTheNext);

        await worker.StopAsync(CancellationToken.None);
        foreach (var day in days)
        {
            (await ReadSheetAsync(day)).Entries.Should().BeEmpty();
        }

        _log.All("SkippedSheets").Should().Equal(1, 0);
        _log.Lines.Should().ContainSingle(line => line.Level == LogLevel.Error);
    }

    /// <summary>
    /// A pass whose every query times out, logs each of its steps, and the next pass runs in full.
    /// </summary>
    [Fact]
    public async Task APassThatTimesOutThroughout_LogsEachStep_AndTheNextPassStillRuns()
    {
        var (_, enrollment, day) = await StoreAnEvaluatedSheetAsync();
        var answering = false;
        var queries = new EachQuery((_, _) => Volatile.Read(ref answering) ? Task.CompletedTask : throw TimedOut());
        var clock = new ManualClock(LongAfter);
        await using var services = Services(queries);
        using var worker = Worker(services, new ParticipantRetentionOptions { ReportOnly = false }, clock);
        await worker.StartAsync(CancellationToken.None);

        var untilTheNext = await FinishAPassAsync(clock, await clock.NextDelayAsync());

        _log.All("Step").Should().Equal("the sheet keys", "the refusal keys", "the enrollment count", "the warned member keys", "the expired enrollment keys");
        _log.All("FailureType").Should().AllBeEquivalentTo(nameof(TaskCanceledException));

        Volatile.Write(ref answering, true);
        await FinishAPassAsync(clock, untilTheNext);

        await worker.StopAsync(CancellationToken.None);
        (await ReadSheetAsync(day)).Entries.Should().BeEmpty();
        (await ReadEnrollmentAsync(enrollment.Id)).Participant.Should().Be(UserId.Create(enrollment.Id.Value));
        _log.All("Step").Should().HaveCount(5);
    }

    /// <summary>
    /// Stopping the host during a pass, while it reads the keys, a chunk or a single row, ends the
    /// worker, without an error.
    /// </summary>
    /// <param name="sheets">How many sheets the pass finds.</param>
    /// <param name="underWay">The query the stop interrupts.</param>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 2)]
    public async Task StoppingTheHost_DuringAPass_EndsTheWorker_WithoutAnError(int sheets, int underWay)
    {
        for (var index = 0; index < sheets; index++)
        {
            await StoreAnEvaluatedSheetAsync();
        }

        var reviewing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var queries = new EachQuery(async (query, stopping) =>
        {
            if (query == underWay)
            {
                reviewing.SetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, stopping);
            }
        });
        var clock = new ManualClock(LongAfter);
        await using var services = Services(queries);
        using var worker = Worker(services, new ParticipantRetentionOptions(), clock);
        await worker.StartAsync(CancellationToken.None);
        clock.Advance(await clock.NextDelayAsync());
        await reviewing.Task.WaitAsync(Patience);

        await worker.StopAsync(CancellationToken.None).WaitAsync(Patience);

        worker.ExecuteTask!.IsCompleted.Should().BeTrue();
        worker.ExecuteTask.IsFaulted.Should().BeFalse("the host stops quietly on a worker its own token canceled");
        _log.Lines.Should().BeEmpty("a shutdown is the one cancellation nobody has to hear about");
    }

    /// <summary>
    /// A cleanup pass removes sheet details and leaves the enrollments, their agreed prices, their seat
    /// changes and the amount an exclusion refunds exactly as they were (RET-04, FIN-05).
    /// </summary>
    [Fact]
    public async Task ACleanupPass_KeepsEnrollmentsPricesSeatChangesAndExclusionRefunds()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(occurrence => occurrence.Schedule.StartsAt).ToArray();
        var start = days[0].FirstStart;
        var kept = PublishedSessions.Enroll(session, UserId.Generate());
        var excluded = PublishedSessions.Enroll(session, UserId.Generate());
        EnrollmentDomainService.ChangeSeat(session, kept, days[1].Id, DeliveryChoice.Remote, Moments.Now.AddDays(1)).ShouldBeSuccess();
        var sheet = AttendanceSheet.Open(session, days[0].Id, [kept, excluded], start).ShouldBeSuccess();
        sheet.RecordMark(kept.Id, AttendanceMark.Present, UserId.Generate(), start).ShouldBeSuccess();
        sheet.RecordObservation(kept.Id, Evaluations.Observation("Confidential", start)).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(kept.Id, 7, null, [], start), session.Status).ShouldBeSuccess();
        var trainer = UserId.Generate();
        foreach (var at in new[] { start, start.AddHours(1) })
        {
            EnrollmentDomainService.RecordReprimand(session, excluded, trainer, session.TrainerId, false,
                ReprimandSeverity.Serious, at, Justifications.Of("Recorded incident")).ShouldBeSuccess();
        }

        var motive = ExclusionMotive.Create("DisturbsOthers", "Explained at the meeting").ShouldBeSuccess();
        EnrollmentDomainService.Exclude(session, excluded, trainer, session.TrainerId, false, motive, start.AddHours(1))
            .ShouldBeSuccess();
        sheet.Close(days[0].Schedule.EndsAt).ShouldBeSuccess();
        await using (var context = _store.OpenSession())
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
            new EnrollmentRepository(context).Add(kept);
            new EnrollmentRepository(context).Add(excluded);
            new AttendanceSheetRepository(context).Add(sheet);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var refundBefore = await ExclusionRefundAsync(excluded.Id);
        refundBefore.Should().NotBeNull();

        await RunOnePassAsync(new ParticipantRetentionOptions { ReportOnly = false });

        var cleaned = await ReadSheetAsync(days[0].Id);
        cleaned.Entries.Should().BeEmpty();
        cleaned.Evaluations.Should().BeEmpty();
        cleaned.Outcome.Should().Be(sheet.Outcome);
        var keptAfter = await ReadEnrollmentAsync(kept.Id);
        keptAfter.Status.Should().Be(EnrollmentStatus.Confirmed);
        keptAfter.Participant.Should().NotBe(kept.Participant);
        keptAfter.Participant.Value.Should().Be(kept.Id.Value);
        keptAfter.AgreedPrice.Should().Be(kept.AgreedPrice);
        keptAfter.SeatChanges.Should().BeEquivalentTo(kept.SeatChanges);
        keptAfter.SeatChanges.Should().ContainSingle();
        var excludedAfter = await ReadEnrollmentAsync(excluded.Id);
        excludedAfter.Participant.Should().NotBe(excluded.Participant);
        excludedAfter.Reprimands.Should().BeEmpty();
        excludedAfter.ExclusionMotive.Should().BeNull();
        excludedAfter.Status.Should().Be(EnrollmentStatus.Excluded);
        excludedAfter.AgreedPrice.Should().Be(excluded.AgreedPrice);
        excludedAfter.ExcludedAt.Should().Be(excluded.ExcludedAt);
        (await ExclusionRefundAsync(excluded.Id)).Should().Be(refundBefore);
        _log.Single("DueSheets").Should().Be(1);
    }

    /// <summary>
    /// AC-ENR-96. The pass that unlinks an enrollment makes its answer to a survey forget its author too, and keeps the
    /// stars and the comments. In report-only mode, or for a session on hold, both keep naming the participant.
    /// </summary>
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task Unlinking_ForgetsWhoAnsweredTheSurvey_InTheSamePass(bool reportOnly, bool held, bool unlinked)
    {
        var completedAt = Moments.Now.AddDays(31);
        var surveyed = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 1, completedAt);
        var enrollment = surveyed.Present[0];
        var answer = await PublishedSessions.AnswerAsync(_store, surveyed, enrollment, completedAt, "Attentive.");

        await RunOnePassAsync(new ParticipantRetentionOptions
        {
            ReportOnly = reportOnly,
            HeldSessionIds = held ? [surveyed.Session.Id.Value] : []
        });

        (await ReadEnrollmentAsync(enrollment.Id)).Participant.Value
            .Should().Be(unlinked ? enrollment.Id.Value : enrollment.Participant.Value);
        await using var read = _store.OpenSession();
        var stored = (await new FeedbackAnswerRepository(read).GetByEnrollmentsAsync([enrollment.Id])).Single();
        stored.Author.Value.Should().Be(unlinked ? answer.Id.Value : enrollment.Participant.Value);
        stored.TrainerReview.Should().Be(answer.TrainerReview);
        stored.TrainingReview.Should().Be(answer.TrainingReview);
    }

    /// <summary>
    /// AC-ENR-124. While the warning still counts, unlinking the enrollment deletes the answer the administration removed,
    /// because both hold the instant of the removal. The warning runs to its end. A held session keeps the answer and its
    /// author.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Unlinking_DeletesARemovedAnswer_WhileItsWarningCounts(bool held)
    {
        var pass = LongAfter.AddDays(1);
        var (enrollment, removed) = await RemoveAnAnswerAsync(pass.AddDays(-90).AddMilliseconds(1));

        await RunOnePassAsync(
            new ParticipantRetentionOptions
            {
                HourUtc = pass.Hour,
                ReportOnly = false,
                HeldSessionIds = held ? [enrollment.TrainingSessionId.Value] : [],
            },
            pass.AddHours(-1));

        await using var read = _store.OpenSession();
        var stored = await new RemovedAnswerRepository(read).GetByIdAsync(removed.Id);
        if (held)
        {
            stored!.Author.Should().Be(enrollment.Participant);
        }
        else
        {
            stored.Should().BeNull();
        }

        FeedbackRight.ActiveWarnings(await new FeedbackRightRepository(read).GetByMemberAsync(enrollment.Participant), pass)
            .Should().ContainSingle().Which.DecidedAt.Should().Be(removed.RemovedAt);
    }

    /// <summary>
    /// AC-ENR-124. At the exact end of the warning, the same pass erases it and the removed answer forgets its author. The
    /// administration keeps what it decided.
    /// </summary>
    [Fact]
    public async Task Unlinking_ForgetsWhoseAnswerWasRemoved_OnceItsWarningHasEnded()
    {
        var pass = LongAfter.AddDays(1);
        var (enrollment, removed) = await RemoveAnAnswerAsync(pass.AddDays(-90));

        await RunOnePassAsync(new ParticipantRetentionOptions { HourUtc = pass.Hour, ReportOnly = false }, pass.AddHours(-1));

        await using var read = _store.OpenSession();
        var stored = (await new RemovedAnswerRepository(read).GetByIdAsync(removed.Id))!;
        stored.AuthorIsForgotten.Should().BeTrue();
        stored.EnrollmentId.Should().Be(enrollment.Id);
        stored.RemovedAt.Should().Be(removed.RemovedAt);
        (await new FeedbackRightRepository(read).GetByMemberAsync(enrollment.Participant)).Should().BeNull();
    }

    /// <summary>
    /// AC-RET-04. What has ended is erased every night, also while the cleanup of participant data only reports. A member
    /// with an active warning keeps that one, and nothing is left of somebody whose suspension is over.
    /// </summary>
    [Fact]
    public async Task EndedWarnings_AreErased_EvenWhenCleanupOnlyReports()
    {
        var due = await StoreARefusalAsync();
        var pass = LongAfter.AddDays(1);
        var warned = UserId.Generate();
        var free = UserId.Generate();
        var untouched = UserId.Generate();
        await PublishedSessions.WarnAsync(_store, warned, pass.AddDays(-90), pass.AddDays(-1));
        await PublishedSessions.WarnAsync(_store, free, pass.AddDays(-93), pass.AddDays(-92), pass.AddDays(-91));
        await PublishedSessions.WarnAsync(_store, untouched, pass.AddDays(-3), pass.AddDays(-2), pass.AddDays(-1));

        await RunOnePassAsync(new ParticipantRetentionOptions { HourUtc = pass.Hour, ReportOnly = true }, pass.AddHours(-1));

        await using var read = _store.OpenSession();
        var rights = new FeedbackRightRepository(read);
        FeedbackRight.ActiveWarnings(await rights.GetByMemberAsync(warned), DateTimeOffset.MinValue)
            .Should().ContainSingle("the ended one is no longer stored").Which.DecidedAt.Should().Be(pass.AddDays(-1));
        (await rights.GetByMemberAsync(free)).Should().BeNull();
        FeedbackRight.ActiveWarnings(await rights.GetByMemberAsync(untouched), pass).Should().HaveCount(3);
        (await ReadEnrollmentAsync(due.Id)).Participant.Should().Be(due.Participant, "participant data only gets a report");
        _log.Single("WarnedMembers").Should().Be(3);
        _log.Single("ErasedWarnings").Should().Be(2);
        Written().Should().NotContain(line => line.Contains(warned.Value.ToString(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The enrollment leaves every list as its 24 months close, but keeps its participant through the
    /// 31 days that follow. The first pass at or after their end unlinks it (RET-01, RET-04).
    /// </summary>
    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(1, ParticipantRetention.UnlinkingGraceDays, false)]
    [InlineData(0, ParticipantRetention.UnlinkingGraceDays, true)]
    public async Task Unlinking_Waits31DaysAfterTheWindowCloses(int laterMilliseconds, int days, bool unlinked)
    {
        // The worker cuts off at HourUtc:00:00.000, so the stored end moves instead of the pass: a
        // millisecond later puts the pass just before the deadline.
        var end = Moments.Now.AddMilliseconds(laterMilliseconds);
        var refused = await StoreARefusalAsync(end);
        var closes = end.AddMonths(ParticipantRetention.EnrollmentMonths);
        var pass = Moments.Now.AddMonths(ParticipantRetention.EnrollmentMonths).AddDays(days);
        (await VisiblePageOfAsync(refused.Participant, closes.AddTicks(-1))).TotalCount.Should().Be(1);

        await RunOnePassAsync(new ParticipantRetentionOptions { HourUtc = pass.Hour, ReportOnly = false }, pass.AddHours(-1));

        (await ReadEnrollmentAsync(refused.Id)).Participant.Should().Be(unlinked ? UserId.Create(refused.Id.Value) : refused.Participant);
        (await VisiblePageOfAsync(refused.Participant, pass)).TotalCount.Should().Be(0);
        _log.Single("RetainedEnrollments").Should().Be(1);
        _log.Single("UnlinkingDueEnrollments").Should().Be(unlinked ? 1 : 0);
        _log.Single("HeldUnlinkingDueEnrollments").Should().Be(0);
    }

    /// <summary>At the end of the 31 days, report-only and a hold each leave the participant linked.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Unlinking_AtItsDeadline_WaitsForCleanupAndForAHold(bool reportOnly, bool held)
    {
        var refused = await StoreARefusalAsync();
        var due = Moments.Now.AddMonths(ParticipantRetention.EnrollmentMonths).AddDays(ParticipantRetention.UnlinkingGraceDays);

        await RunOnePassAsync(
            new ParticipantRetentionOptions
            {
                HourUtc = due.Hour,
                ReportOnly = reportOnly,
                HeldSessionIds = held ? [refused.TrainingSessionId.Value] : [],
            },
            due.AddHours(-1));

        (await ReadEnrollmentAsync(refused.Id)).Participant.Should().Be(refused.Participant);
        _log.Single("UnlinkingDueEnrollments").Should().Be(held ? 0 : 1);
        _log.Single("HeldUnlinkingDueEnrollments").Should().Be(held ? 1 : 0);
    }

    /// <summary>
    /// The count says what cleanup would unlink, so it falls to zero once a pass has unlinked the row,
    /// while the row stays retained (RET-05).
    /// </summary>
    [Fact]
    public async Task Unlinking_TheNightAfterCleanup_ReportsNoneDue()
    {
        var refused = await StoreARefusalAsync();
        var settings = new ParticipantRetentionOptions { HourUtc = LongAfter.Hour, ReportOnly = false };

        await RunOnePassAsync(settings, LongAfter.AddHours(-1));
        await RunOnePassAsync(settings, LongAfter.AddDays(1).AddHours(-1));

        (await ReadEnrollmentAsync(refused.Id)).Participant.Should().Be(UserId.Create(refused.Id.Value));
        _log.All("UnlinkingDueEnrollments").Should().Equal(1, 0);
        _log.All("HeldUnlinkingDueEnrollments").Should().Equal(0, 0);
        _log.All("RetainedEnrollments").Should().Equal(1, 1);
    }

    private async Task<PagedResult<Enrollment>> VisiblePageOfAsync(UserId participant, DateTimeOffset now)
    {
        await using var context = _store.OpenSession();
        return await new EnrollmentRepository(context).GetPageByParticipantAsync(participant, new PageRequest(), now);
    }

    private async Task RunOnePassAsync(ParticipantRetentionOptions settings, DateTimeOffset? start = null)
    {
        var clock = new ManualClock(start ?? LongAfter);
        await using var services = Services();
        using var worker = Worker(services, settings, clock);
        await worker.StartAsync(CancellationToken.None);

        clock.Advance(await clock.NextDelayAsync());

        // The worker asks for its next delay only once the whole pass is over.
        (await clock.NextDelayAsync()).Should().Be(TimeSpan.FromDays(1));
        await worker.StopAsync(CancellationToken.None);
    }

    // Runs the pass the worker waits for, and answers how long it then waits for the next one.
    private static async Task<TimeSpan> FinishAPassAsync(ManualClock clock, TimeSpan wait)
    {
        clock.Advance(wait);
        var waitForTheNext = clock.NextDelayAsync;

        return (await waitForTheNext.Should().NotThrowAsync("a timeout is not a shutdown, so the pass ends and another follows")).Subject;
    }

    private static TaskCanceledException TimedOut() => new("the database did not answer in time");

    private ParticipantRetentionWorker Worker(ServiceProvider services, ParticipantRetentionOptions settings, TimeProvider clock)
        => new(services.GetRequiredService<IServiceScopeFactory>(), Options.Create(settings), clock, _log);

    // The registrations the hosts make for the batch, over this test's database.
    private ServiceProvider Services(params IInterceptor[] interceptors)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => _store.OpenSession(interceptors));
        services.AddScoped<IAttendanceSheetRepository, AttendanceSheetRepository>();
        services.AddScoped<IEnrollmentRepository, EnrollmentRepository>();
        services.AddScoped<IFeedbackAnswerRepository, FeedbackAnswerRepository>();
        services.AddScoped<IRemovedAnswerRepository, RemovedAnswerRepository>();
        services.AddScoped<IFeedbackRightRepository, FeedbackRightRepository>();
        services.AddScoped<ISchedulingUnitOfWork, SchedulingUnitOfWork>();
        services.AddScoped<ParticipantRetentionBatch>();
        return services.BuildServiceProvider(validateScopes: true);
    }

    private IEnumerable<string> Written()
        => _log.Lines.SelectMany(line => line.Values.Select(value => Convert.ToString(value.Value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty)
            .Append(line.Message));

    // A session whose only occurrence was taken, observed and graded, closed unless asked otherwise.
    private async Task<(TrainingSession Session, Enrollment Enrollment, TrainingOccurrenceId Day)> StoreAnEvaluatedSheetAsync(
        bool close = true)
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
        var day = session.Occurrences.Single();
        var after = day.Schedule.EndsAt.AddHours(1);
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], after).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, UserId.Generate(), after).ShouldBeSuccess();
        sheet.RecordObservation(enrollment.Id, Evaluations.Observation("Confidential", after)).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(enrollment.Id, 7, null, [], after), session.Status).ShouldBeSuccess();
        if (close)
        {
            sheet.Close(after).ShouldBeSuccess();
        }

        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        new EnrollmentRepository(context).Add(enrollment);
        new AttendanceSheetRepository(context).Add(sheet);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return (session, enrollment, day.Id);
    }

    private async Task<(Enrollment Enrollment, RemovedAnswer Removed)> RemoveAnAnswerAsync(DateTimeOffset removedAt)
    {
        var completedAt = Moments.Now.AddDays(31);
        var surveyed = await PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), 1, completedAt);
        var enrollment = surveyed.Present[0];
        await PublishedSessions.AnswerAsync(_store, surveyed, enrollment, completedAt, "Idiot.");
        return (enrollment, await PublishedSessions.RemoveAnswerAsync(_store, enrollment, removedAt));
    }

    private async Task<Enrollment> StoreARefusalAsync(DateTimeOffset? refusedAt = null)
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = PublishedSessions.Planned(calendar, days: 30);
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
        var motive = ConductMotive.Create("Other", "Private explanation").ShouldBeSuccess();
        EnrollmentDomainService.Refuse(session, enrollment, motive, refusedAt ?? Moments.Now).ShouldBeSuccess();

        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        new EnrollmentRepository(context).Add(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return enrollment;
    }

    private async Task<AttendanceSheet> ReadSheetAsync(TrainingOccurrenceId day)
    {
        await using var context = _store.OpenSession();
        return (await new AttendanceSheetRepository(context).GetByOccurrenceAsync(day))!;
    }

    private async Task<Enrollment> ReadEnrollmentAsync(EnrollmentId id)
    {
        await using var context = _store.OpenSession();
        return (await new EnrollmentRepository(context).GetByIdAsync(id))!;
    }

    private async Task<decimal?> ExclusionRefundAsync(EnrollmentId id)
    {
        await using var context = _store.OpenSession();
        return (await new ExclusionRefundQuery(context).GetByEnrollmentIdsAsync([id.Value]))[id.Value];
    }

    // Runs before each query of the worker, counted from one, with the token the query was given.
    private sealed class EachQuery(Func<int, CancellationToken, Task> run) : DbCommandInterceptor
    {
        private int _queries;

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            await run(Interlocked.Increment(ref _queries), cancellationToken);
            return result;
        }
    }
}
