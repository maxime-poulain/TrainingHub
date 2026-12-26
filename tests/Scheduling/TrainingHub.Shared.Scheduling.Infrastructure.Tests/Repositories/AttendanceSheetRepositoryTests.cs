using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Retention;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>
/// The attendance sheet is written through one session and read back through another, so the
/// answers come from the mapping and not from the objects a test still holds (ADR 0145).
/// </summary>
public sealed class AttendanceSheetRepositoryTests : IAsyncLifetime
{
    private static readonly DateTimeOffset AfterTheDay = Moments.Now.AddDays(30).AddHours(4);

    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// A sheet comes back with its day, its roster, its marks and no outcome, and keeps a mark a
    /// trainer changed.
    /// </summary>
    [Fact]
    public async Task ASheet_ComesBackWithItsDay_ItsRoster_AndItsMarks()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], AfterTheDay).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Late, UserId.Generate(), AfterTheDay).ShouldBeSuccess();
        await AddAsync(sheet);

        var read = (await ReadAsync(day.Id))!;

        read.TrainingSessionId.Should().Be(session.Id);
        read.TrainerId.Should().Be(session.TrainerId);
        read.Schedule.Should().Be(day.Schedule);
        read.Outcome.Should().BeNull();
        read.Entries.Should().ContainSingle()
            .Which.Should().Be(AttendanceEntry.Create(enrollment.Id, DeliveryChoice.Onsite, AttendanceMark.Late).ShouldBeSuccess());
    }

    /// <summary>Old roster documents remain readable and gain a history on the first change.</summary>
    [Fact]
    public async Task LegacyEntryKeepsItsFirstCorrectionAndPrivateObservations()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        await AddAsync(AttendanceSheet.Open(session, day.Id, [enrollment], AfterTheDay).ShouldBeSuccess());
        var author = UserId.Generate();
        var at = AfterTheDay.AddTicks(1);
        await using (var context = _store.OpenSession())
        {
            var legacy = $$"""[{"EnrollmentId":"{{enrollment.Id.Value}}","Seat":"Onsite","Mark":"Late"}]""";
            await context.Database.ExecuteSqlAsync($"UPDATE [AttendanceSheet] SET [Entries] = {legacy}");
            var repository = new AttendanceSheetRepository(context);
            var sheet = (await repository.GetByOccurrenceAsync(day.Id))!;
            sheet.Entries.Single().Corrections.Should().BeEmpty();
            sheet.Entries.Single().Observations.Should().BeEmpty();
            sheet.Entries.Single().Times.Should().BeEmpty();
            var arrival = AttendanceInterval.Create(sheet.Schedule.StartsAt.AddMinutes(5), null).ShouldBeSuccess();
            var observed = AttendanceTime.Create(sheet.Schedule, [arrival], null, null, author, at).ShouldBeSuccess();
            sheet.RecordTime(enrollment.Id, observed, 0, at).ShouldBeSuccess();
            sheet.RecordMark(enrollment.Id, AttendanceMark.Absent, author, at).ShouldBeSuccess();
            sheet.RecordObservation(enrollment.Id, Evaluations.Observation("No prior notice", at)).ShouldBeSuccess();
            sheet.RecordObservation(enrollment.Id, Evaluations.Observation("Called later", at.AddMinutes(2))).ShouldBeSuccess();
            repository.Update(sheet);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var entry = (await ReadAsync(day.Id))!.Entries.Single();
        entry.Mark.Should().Be(AttendanceMark.Absent);
        entry.Corrections.Should().ContainSingle().Which.Should().Be(
            AttendanceCorrection.Create(AttendanceMark.Late, AttendanceMark.Absent, author, at).ShouldBeSuccess());
        var time = entry.Times.Should().ContainSingle().Which;
        time.Visits.Single().Until.Should().BeNull();
        time.Author.Should().Be(author);
        time.RecordedAt.Should().Be(at);
        time.Breaks.Should().BeNull();
        time.Minutes.Should().BeNull();
        entry.Observations.Select(item => item.Text).Should().Equal("No prior notice", "Called later");
        entry.Observations[^1].RecordedAt.Should().Be(at.AddMinutes(2));
    }

    /// <summary>Corrections stored before roles existed belong to the trainer and survive a later administrative change.</summary>
    [Fact]
    public async Task AdministrativeCorrection_PreservesLegacyTrainerHistoryAndPrivateReason()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        await AddAsync(AttendanceSheet.Open(session, day.Id, [enrollment], AfterTheDay).ShouldBeSuccess());
        var trainer = UserId.Generate();
        var administrator = UserId.Generate();
        var reason = AttendanceCorrectionReason.Create("Signed register").ShouldBeSuccess();
        var now = AfterTheDay.AddDays(10);
        await using (var context = _store.OpenSession())
        {
            var legacy = $$"""
                [{"EnrollmentId":"{{enrollment.Id.Value}}","Seat":"Onsite","Mark":"Late","Corrections":[
                    {"PreviousMark":"Absent","NewMark":"Late","Author":"{{trainer.Value}}","CorrectedAt":"{{AfterTheDay:O}}"}
                ]}]
                """;
            await context.Database.ExecuteSqlAsync($"UPDATE [AttendanceSheet] SET [Entries] = {legacy}");
            var repository = new AttendanceSheetRepository(context);
            var sheet = (await repository.GetByOccurrenceAsync(day.Id))!;
            sheet.Entries.Single().IsMarkLocked.Should().BeFalse();
            sheet.CorrectMarkByAdministrator(enrollment.Id, AttendanceMark.Late, AttendanceMark.Present, reason, administrator, now)
                .ShouldBeSuccess();
            repository.Update(sheet);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var entry = (await ReadAsync(day.Id))!.Entries.Single();
        entry.IsMarkLocked.Should().BeTrue();
        entry.Corrections.Should().Equal(
            AttendanceCorrection.Create(AttendanceMark.Absent, AttendanceMark.Late, trainer, AfterTheDay).ShouldBeSuccess(),
            AttendanceCorrection.Create(AttendanceMark.Late, AttendanceMark.Present, administrator, now, reason).ShouldBeSuccess());
    }

    /// <summary>Both the initial grade and its amendment survive different EF Core contexts.</summary>
    [Fact]
    public async Task Evaluations_RoundTripEveryRevision()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], AfterTheDay).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, UserId.Generate(), AfterTheDay).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(enrollment.Id, 6, null, [], AfterTheDay), session.Status).ShouldBeSuccess();
        await AddAsync(sheet);
        var amended = AfterTheDay.AddMinutes(2);

        await using (var context = _store.OpenSession())
        {
            var repository = new AttendanceSheetRepository(context);
            var loaded = (await repository.GetByOccurrenceAsync(day.Id))!;
            loaded.Evaluate(Evaluations.Of(enrollment.Id, 2, "More practice", ["NotActive"], amended), session.Status)
                .ShouldBeSuccess();
            repository.Update(loaded);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var revisions = (await ReadAsync(day.Id))!.Evaluations;
        revisions.Should().Equal(
            Evaluations.Of(enrollment.Id, 6, null, [], AfterTheDay),
            Evaluations.Of(enrollment.Id, 2, "More practice", ["NotActive"], amended));
    }

    /// <summary>
    /// What a trainer declares comes back whole: the outcome, its cause and its note.
    /// </summary>
    [Fact]
    public async Task AnOccurrenceNotGiven_ComesBackWithItsCause_AndItsNote()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], AfterTheDay).ShouldBeSuccess();
        var note = CancellationNote.Create("The room flooded.").ShouldBeSuccess();
        sheet.DeclareNotGiven(NotGivenCause.VenueUnavailable, note, AfterTheDay).ShouldBeSuccess();
        await AddAsync(sheet);

        var outcome = (await ReadAsync(day.Id))!.Outcome!;

        outcome.Kind.Should().Be(OccurrenceOutcome.NotGivenName);
        outcome.Cause.Should().Be(NotGivenCause.VenueUnavailable);
        outcome.Note.Should().Be(note);
        outcome.RecordedAt.Should().Be(AfterTheDay);
        outcome.SaysTheOccurrenceWasGiven.Should().BeFalse();
    }

    /// <summary>A sheet written before the rename retains its recorded outcome, cause and note.</summary>
    [Fact]
    public async Task AnExistingOutcomeDocument_StillDescribesTheOccurrence()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var occurrence = session.Occurrences.Single();
        await AddAsync(AttendanceSheet.Open(session, occurrence.Id, [enrollment], AfterTheDay).ShouldBeSuccess());
        const string earlier =
            """{"Kind":"NotGiven","RecordedAt":"2027-03-31T12:00:00+00:00","Cause":"VenueUnavailable","Note":"The room flooded."}""";
        await _store.ExecuteAsync($"""UPDATE "AttendanceSheet" SET "Outcome" = {earlier}""");

        var stored = (await ReadAsync(occurrence.Id))!;

        var note = CancellationNote.Create("The room flooded.").ShouldBeSuccess();
        stored.Outcome.Should().Be(OccurrenceOutcome.NotGiven(NotGivenCause.VenueUnavailable, note, AfterTheDay));
    }

    /// <summary>
    /// An update writes the outcome a later session gives the sheet.
    /// </summary>
    [Fact]
    public async Task AnUpdate_WritesTheOutcomeOfTheDay()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        await AddAsync(AttendanceSheet.Open(session, day.Id, [enrollment], AfterTheDay).ShouldBeSuccess());

        await using (var context = _store.OpenSession())
        {
            var repository = new AttendanceSheetRepository(context);
            var sheet = (await repository.GetByOccurrenceAsync(day.Id))!;
            sheet.Close(AfterTheDay).ShouldBeSuccess();
            repository.Update(sheet);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await ReadAsync(day.Id))!.Outcome!.Kind.Should().Be(OccurrenceOutcome.GivenName);
    }

    /// <summary>
    /// A day has one sheet, whatever two hosts try.
    /// </summary>
    [Fact]
    public async Task ADay_HasOneSheetOnly()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        await AddAsync(AttendanceSheet.Open(session, day.Id, [enrollment], AfterTheDay).ShouldBeSuccess());

        var second = async () => await AddAsync(AttendanceSheet.Open(session, day.Id, [enrollment], AfterTheDay).ShouldBeSuccess());

        await second.Should().ThrowAsync<DbUpdateException>();
    }

    /// <summary>
    /// Asked which days of a session have an outcome, the repository names the days that do.
    /// </summary>
    [Fact]
    public async Task TheDaysWithAnOutcome_AreTheOnesAnOutcomeWasWrittenFor()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], AfterTheDay).ShouldBeSuccess();
        await AddAsync(sheet);

        await using (var context = _store.OpenSession())
        {
            (await new AttendanceSheetRepository(context).GetOccurrencesWithAnOutcomeAsync([day.Id])).Should().BeEmpty();
        }

        await using (var context = _store.OpenSession())
        {
            var repository = new AttendanceSheetRepository(context);
            var open = (await repository.GetByOccurrenceAsync(day.Id))!;
            open.Close(AfterTheDay).ShouldBeSuccess();
            repository.Update(open);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var reading = _store.OpenSession();
        (await new AttendanceSheetRepository(reading).GetOccurrencesWithAnOutcomeAsync([day.Id])).Should().Equal(day.Id);
    }

    /// <summary>A hold or a preview leaves all evidence intact. Replaying a committed pass changes nothing.</summary>
    [Fact]
    public async Task Retention_RespectsHoldsAndRemovesPrivateDataInStages()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], AfterTheDay).ShouldBeSuccess();
        sheet.RecordMark(enrollment.Id, AttendanceMark.Present, UserId.Generate(), AfterTheDay).ShouldBeSuccess();
        sheet.RecordObservation(enrollment.Id, Evaluations.Observation("Confidential", AfterTheDay)).ShouldBeSuccess();
        sheet.Evaluate(Evaluations.Of(enrollment.Id, 7, null, [], AfterTheDay), session.Status).ShouldBeSuccess();
        sheet.Close(AfterTheDay).ShouldBeSuccess();
        await AddAsync(sheet);
        await using (var context = _store.OpenSession())
        {
            context.OccurrenceReminders.Add(new OccurrenceReminder(
                enrollment.Id, day.Id, day.Schedule.StartsAt, false, day.Schedule.StartsAt.AddDays(-1)));
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var settings = new ParticipantRetentionOptions();
        var first = day.Schedule.EndsAt.AddMonths(12);
        var last = day.Schedule.EndsAt.AddMonths(24);
        (await ReviewAsync(last)).Should().Be((1, 1, 1));
        settings.ReportOnly = false;
        settings.HeldSessionIds = [session.Id.Value];
        (await ReviewAsync(last)).Should().Be((1, 0, 0));
        (await ReadAsync(day.Id))!.Evaluations.Should().ContainSingle();

        settings.HeldSessionIds = [];
        (await ReviewAsync(first)).Should().Be((1, 1, 0));
        var retained = (await ReadAsync(day.Id))!;
        retained.Evaluations.Should().BeEmpty();
        retained.Entries.Single().Observations.Should().BeEmpty();
        retained.Entries.Single().Mark.Should().Be(AttendanceMark.Present);

        (await ReviewAsync(last)).Should().Be((1, 1, 1));
        (await ReviewAsync(last)).Should().Be((1, 0, 0));
        var cleaned = (await ReadAsync(day.Id))!;
        cleaned.Entries.Should().BeEmpty();
        cleaned.Outcome.Should().Be(sheet.Outcome);

        async Task<(int Scanned, int Due, int Reminders)> ReviewAsync(DateTimeOffset now)
        {
            await using var context = _store.OpenSession();
            var batch = new ParticipantRetentionBatch(context,
                new AttendanceSheetRepository(context), new EnrollmentRepository(context), new FeedbackAnswerRepository(context),
                new RemovedAnswerRepository(context), new FeedbackRightRepository(context), new SchedulingUnitOfWork(context));
            return await batch.ProcessAsync(now, settings, await batch.SheetIdsAsync());
        }
    }

    /// <summary>A legacy interruption reads as pending until actual minutes arrive. Read every change afresh.</summary>
    [Fact]
    public async Task InterruptedTeachingAndCorrections_SurviveReloadAndRepriceTheEnrollment()
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = PublishedSessions.Enroll(session, UserId.Generate());
        var day = session.Occurrences.Single();
        var at = day.FirstStart.AddMinutes(85);
        var trainer = Cancellations.Trainer;
        var administrator = UserId.Generate();
        var reason = AttendanceCorrectionReason.Create("Break originally counted as instruction").ShouldBeSuccess();
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(at)).ShouldBeSuccess();
        EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();
        await using (var context = _store.OpenSession())
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
            new EnrollmentRepository(context).Add(enrollment);
            new AttendanceSheetRepository(context).Add(AttendanceSheet.Open(session, day.Id, [enrollment], at).ShouldBeSuccess());
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var legacy = $$"""{"Kind":"Interrupted","RecordedAt":"{{at:O}}","Cause":null,"Note":null}""";
        await _store.ExecuteAsync($"UPDATE [AttendanceSheet] SET [Outcome] = {legacy}");
        await CheckRefundAsync(null, pending: true);
        await using (var context = _store.OpenSession())
        {
            var repository = new AttendanceSheetRepository(context);
            var sheet = (await repository.GetByOccurrenceAsync(day.Id))!;
            sheet.Outcome!.TeachingRecords.Should().BeEmpty();
            sheet.DeclareTaughtMinutes(session, Evaluations.Minutes(60), trainer, at).ShouldBeSuccess();
            repository.Update(sheet);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await CheckRefundAsync(363m, pending: false);
        await using (var context = _store.OpenSession())
        {
            var repository = new AttendanceSheetRepository(context);
            var sheet = (await repository.GetByOccurrenceAsync(day.Id))!;
            sheet.CorrectTaughtMinutesByAdministrator(Evaluations.Minutes(60), Evaluations.Minutes(30), reason, administrator, at.AddDays(1))
                .ShouldBeSuccess();
            repository.Update(sheet);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await CheckRefundAsync(453.75m, pending: false);
        var read = (await ReadAsync(day.Id))!.Outcome!;
        read.Kind.Should().Be(OccurrenceOutcome.InterruptedName);
        read.TeachingRecords.Should().Equal(
            TeachingRecord.Create(Evaluations.Minutes(60), trainer, at).ShouldBeSuccess(),
            TeachingRecord.Create(Evaluations.Minutes(30), administrator, at.AddDays(1), reason).ShouldBeSuccess());

        async Task CheckRefundAsync(decimal? expected, bool pending)
        {
            await using var context = _store.OpenSession();
            var refunds = await new EnrollmentRefundQuery(context).GetByEnrollmentIdsAsync([enrollment.Id.Value]);
            var refund = refunds[enrollment.Id.Value];
            refund.RefundPending.Should().Be(pending);
            refund.FullRefundDue.Should().BeNull();
            refund.PartialRefundDue.Should().Be(expected);
        }
    }

    private async Task<(TrainingSession Session, Enrollment Enrollment)> StoreASessionAsync()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = PublishedSessions.Planned(calendar, days: 30);
        var enrollment = PublishedSessions.Enroll(session, UserId.Create(Guid.NewGuid()));

        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        new EnrollmentRepository(context).Add(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return (session, enrollment);
    }

    private async Task AddAsync(AttendanceSheet sheet)
    {
        await using var context = _store.OpenSession();
        new AttendanceSheetRepository(context).Add(sheet);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<AttendanceSheet?> ReadAsync(TrainingOccurrenceId day)
    {
        await using var context = _store.OpenSession();

        return await new AttendanceSheetRepository(context).GetByOccurrenceAsync(day);
    }

    /// <summary>
    /// The queue offers approval of a missing mark from the instant the trainer's window closes, and the
    /// mark it supplies reloads with its author and reason.
    /// </summary>
    [Fact]
    public async Task Reviews_AMissingMarkAfterTheWindow_IsApprovedAndReloaded()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], AfterTheDay).ShouldBeSuccess();
        sheet.RequestAttendanceReview(enrollment, enrollment.Participant, AttendanceMark.Late, false, AfterTheDay)
            .ShouldBeSuccess();
        await AddAsync(sheet);
        var closed = sheet.RecordingClosesAt;
        var administrator = UserId.Generate();
        await using (var context = _store.OpenSession())
        {
            (await context.GetPendingReviewsAsync(closed.AddTicks(-1), default).SingleAsync()).CanApprove.Should().BeFalse();
            (await context.GetPendingReviewsAsync(closed, default).SingleAsync()).CanApprove.Should().BeTrue();
            var repository = new AttendanceSheetRepository(context);
            var stored = (await repository.GetByOccurrenceAsync(day.Id))!;
            stored.DecideAttendanceReview(enrollment.Id, ReviewedMark.Create("NotRecorded", 0).ShouldBeSuccess(), AfterTheDay, false,
                true, AttendanceCorrectionReason.Create("Signed register").ShouldBeSuccess(), administrator, closed).ShouldBeSuccess();
            repository.Update(stored);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        var entry = (await ReadAsync(day.Id))!.Entries.Single();
        entry.Mark.Should().Be(AttendanceMark.Late);
        var change = entry.Corrections.Should().ContainSingle().Which;
        change.PreviousMark.Should().Be(AttendanceMark.NotRecorded);
        change.Author.Should().Be(administrator);
        change.Reason!.Text.Should().Be("Signed register");
    }

    /// <summary>Reload a pending request and a decision. A corrupt document fails with the column name.</summary>
    [Fact]
    public async Task Reviews_RoundTripAndDisappearFromTheQueueAfterDecision()
    {
        var (session, enrollment) = await StoreASessionAsync();
        var day = session.Occurrences.Single();
        var sheet = AttendanceSheet.Open(session, day.Id, [enrollment], AfterTheDay).ShouldBeSuccess();
        sheet.RequestAttendanceReview(enrollment, enrollment.Participant, AttendanceMark.Late, false, AfterTheDay)
            .ShouldBeSuccess();
        await AddAsync(sheet);
        var administrator = UserId.Generate();
        await using (var context = _store.OpenSession())
        {
            var pending = await context.GetPendingReviewsAsync(AfterTheDay, default).SingleAsync();
            pending.Review.Should().Be(sheet.Reviews.Single());
            pending.CanApprove.Should().BeFalse();
            var repository = new AttendanceSheetRepository(context);
            var stored = (await repository.GetByOccurrenceAsync(day.Id))!;
            stored.DecideAttendanceReview(enrollment.Id, ReviewedMark.Create("NotRecorded", 0).ShouldBeSuccess(), AfterTheDay, false,
                false, null, administrator, AfterTheDay).ShouldBeSuccess();
            repository.Update(stored);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var read = _store.OpenSession();
        (await read.GetPendingReviewsAsync(AfterTheDay, default).AnyAsync()).Should().BeFalse();
        (await ReadAsync(day.Id))!.Reviews.Single().ReviewedBy.Should().Be(administrator);
        await read.Database.ExecuteSqlRawAsync("UPDATE [AttendanceSheet] SET [Reviews] = REPLACE([Reviews], 'Late', 'Invalid')");
        var load = () => ReadAsync(day.Id);
        await load.Should().ThrowAsync<InvalidOperationException>().WithMessage("*Reviews*");
    }
}
