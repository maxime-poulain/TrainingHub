using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Reviews;
using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Close;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectMark;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectTaughtMinutes;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.DeclareTaughtMinutes;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.DeclareNotGiven;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.EvaluateParticipant;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Open;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordMark;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordTime;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectTime;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordObservation;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Cancel;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ExcludeEnrollment;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// A trainer taking the attendance sheet of a day through its command handlers, and what the query
/// handler then reads, against a database (ADR 0145). The layered stack's own tests say the same.
/// </summary>
/// <remarks>
/// The ready session holds one day, 15 March 2027 from 9:00 to 12:00 in Brussels, which is 08:00 to
/// 11:00 UTC.
/// </remarks>
public sealed class AttendanceSheetHandlerTests : IAsyncLifetime
{
    private static readonly DateTimeOffset DuringTheDay = new(2027, 3, 15, 9, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset AfterTheDay = new(2027, 3, 15, 12, 0, 0, TimeSpan.Zero);

    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// Once the day started the sheet opens, lists the participant by name with no mark yet, and
    /// opening it again changes nothing.
    /// </summary>
    [Fact]
    public async Task Open_OnceTheDayStarted_ListsTheParticipantsByName_AndIsIdempotent()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = DuringTheDay;

        (await OpenAsync(session, day)).ShouldBeSuccess();
        (await OpenAsync(session, day)).ShouldBeSuccess();

        var sheet = (await _fixture.GetAttendanceSheetAsync(session, day))!;
        sheet.Outcome.Should().BeNull();
        var entry = sheet.Entries.Should().ContainSingle().Which;
        (entry.Firstname, entry.Lastname, entry.Seat, entry.Mark).Should().Be(("Ada", "Lovelace", "Onsite", "NotRecorded"));
    }

    /// <summary>
    /// A day that has not started has no sheet to open.
    /// </summary>
    [Fact]
    public async Task Open_BeforeTheDayStarts_IsRefused()
    {
        var (session, day) = await ASessionWithAParticipantAsync();

        (await OpenAsync(session, day)).ShouldBeFailure()
            .Should().Contain(error => error.ErrorCode == AttendanceSheetErrorCodes.NotStarted);
        (await _fixture.GetAttendanceSheetAsync(session, day)).Should().BeNull();
    }

    /// <summary>
    /// The fixture saves without cancellation handlers, reproducing a cancellation before sheets existed.
    /// The trainer cannot turn the missing outcome into a presumption by opening the sheet later.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Open_AfterCancellation_DoesNotRecreateAMissingSheet(bool canceledAtFirstStart)
    {
        var session = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var days = (await _fixture.ReadSessionAsync(session))!.Occurrences.OrderBy(item => item.FirstStart).ToArray();
        var day = days[0].Id.Value;
        _fixture.Now = canceledAtFirstStart ? days[0].FirstStart : AfterTheDay;
        (await _fixture.SendAsync(new CancelTrainingSessionCommand
        {
            TrainingSessionId = session,
            Cause = "TrainerUnavailable"
        })).ShouldBeSuccess();
        _fixture.Now = AfterTheDay.AddDays(10);

        (await OpenAsync(session, day)).ShouldContainError(TrainingSessionErrorCodes.Canceled);
        (await _fixture.GetAttendanceSheetAsync(session, day)).Should().BeNull();

        (await OpenAsync(session, days[1].Id.Value)).ShouldContainError(AttendanceSheetErrorCodes.OccurrenceNotHeld);

        _fixture.SignInAsAnotherTrainer();
        (await OpenAsync(session, day)).ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>
    /// A mark replaces the previous one, and an unknown mark is refused with the sheet's code.
    /// </summary>
    [Fact]
    public async Task RecordMark_ReplacesThePreviousOne_AndRefusesAnUnknownMark()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var enrollment = (await _fixture.GetAttendanceSheetAsync(session, day))!.Entries.Single().EnrollmentId;

        (await MarkAsync(session, day, enrollment, "Late")).ShouldBeSuccess();
        (await MarkAsync(session, day, enrollment, "Present")).ShouldBeSuccess();
        var markResult = await MarkAsync(session, day, enrollment, "Sleeping");

        markResult.ShouldBeFailure().Should().Contain(error => error.ErrorCode == AttendanceSheetErrorCodes.UnknownMark);
        (await _fixture.GetAttendanceSheetAsync(session, day))!.Entries.Single().Mark.Should().Be("Present");
    }

    /// <summary>
    /// The sheet closes once the day ended, never before, and only once.
    /// </summary>
    [Fact]
    public async Task Close_AttestsTheDayOnceItEnded_AndOnlyOnce()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();

        (await CloseAsync(session, day)).ShouldBeFailure().Should().Contain(error => error.ErrorCode == AttendanceSheetErrorCodes.NotOver);
        _fixture.Now = AfterTheDay;
        (await CloseAsync(session, day)).ShouldBeSuccess();
        (await CloseAsync(session, day)).ShouldBeFailure()
            .Should().Contain(error => error.ErrorCode == AttendanceSheetErrorCodes.AlreadyHasOutcome);

        var outcome = (await _fixture.GetAttendanceSheetAsync(session, day))!.Outcome!;
        (outcome.Kind, outcome.RecordedAt).Should().Be((OccurrenceOutcome.GivenName, AfterTheDay));
    }

    /// <summary>
    /// A day not given keeps its cause and its trimmed note; a blank note is none.
    /// </summary>
    [Fact]
    public async Task DeclareNotGiven_KeepsTheCause_AndTheNote()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = AfterTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();

        (await DeclareAsync(session, day, "Nobody")).ShouldBeFailure()
            .Should().Contain(error => error.ErrorCode == AttendanceSheetErrorCodes.UnknownCause);
        (await DeclareAsync(session, day, "VenueUnavailable", "  The pipes burst.  ")).ShouldBeSuccess();

        var outcome = (await _fixture.GetAttendanceSheetAsync(session, day))!.Outcome!;
        (outcome.Kind, outcome.Cause, outcome.Note).Should().Be((OccurrenceOutcome.NotGivenName, "VenueUnavailable", "The pipes burst."));
    }

    /// <summary>
    /// A blank note is no note.
    /// </summary>
    [Fact]
    public async Task DeclareNotGiven_TakesABlankNoteForNone()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = AfterTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();

        (await DeclareAsync(session, day, "Other", "   ")).ShouldBeSuccess();

        (await _fixture.GetAttendanceSheetAsync(session, day))!.Outcome!.Note.Should().BeNull();
    }

    /// <summary>
    /// Another trainer meets nothing, through any command or the query (ADR 0122).
    /// </summary>
    [Fact]
    public async Task AnotherTrainer_FindsNothing_ThroughAnyUseCase()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var enrollment = (await _fixture.GetAttendanceSheetAsync(session, day))!.Entries.Single().EnrollmentId;
        _fixture.SignInAsAnotherTrainer();

        var answers = new[]
        {
            await OpenAsync(session, day),
            await MarkAsync(session, day, enrollment, "Present"),
            await _fixture.SendAsync(new RecordAttendanceObservationCommand
            {
                TrainingSessionId = session, TrainingOccurrenceId = day, EnrollmentId = enrollment, Text = "Late"
            }),
            await CloseAsync(session, day),
            await DeclareAsync(session, day, "Other")
        };

        answers.Should().AllSatisfy(answer =>
            answer.ShouldBeFailure().Should().ContainSingle(error => error.ErrorCode == ErrorCodes.NotFound));
        (await _fixture.GetAttendanceSheetAsync(session, day)).Should().BeNull();
    }

    /// <summary>
    /// An occurrence the session does not have is not found for its own trainer.
    /// </summary>
    [Fact]
    public async Task AnOccurrenceTheSessionDoesNotHave_IsNotFound()
    {
        var (session, _) = await ASessionWithAParticipantAsync();
        _fixture.Now = DuringTheDay;

        (await OpenAsync(session, Guid.NewGuid())).ShouldBeFailure()
            .Should().ContainSingle(error => error.ErrorCode == ErrorCodes.NotFound);
    }

    /// <summary>
    /// A request that lost its race answers a concurrency conflict.
    /// </summary>
    [Fact]
    public async Task ARaceLost_AnswersAConcurrencyConflict()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = AfterTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();

        var result = await _fixture.SendAsync(
            new CloseAttendanceSheetCommand { TrainingSessionId = session, TrainingOccurrenceId = day },
            saveFails: new ConcurrencyConflictException("Lost.", new InvalidOperationException()));

        result.ShouldBeFailure().Should().Contain(error => error.ErrorCode == ErrorCodes.ConcurrencyConflict);
    }

    /// <summary>Invalid amendments never commit, and another trainer sees neither the grade nor the session.</summary>
    [Fact]
    public async Task Evaluate_RefusesInvalidChangesAndReadsTheLatestGrade()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var enrollment = (await _fixture.GetAttendanceSheetAsync(session, day))!.Entries.Single().EnrollmentId;
        (await MarkAsync(session, day, enrollment, "Present")).ShouldBeSuccess();
        EvaluateParticipantCommand Grade(int score, params string[] motives) => new()
        {
            TrainingSessionId = session,
            TrainingOccurrenceId = day,
            EnrollmentId = enrollment,
            Score = score,
            Motives = motives
        };

        (await _fixture.SendAsync(Grade(6))).ShouldBeSuccess();
        (await _fixture.SendAsync(Grade(8))).ShouldBeSuccess();
        (await _fixture.SendAsync(Grade(5), saveFails: new InvalidOperationException()))
            .ShouldContainError(AttendanceSheetErrorCodes.MissingComment);
        (await _fixture.SendAsync(Grade(11), saveFails: new InvalidOperationException()))
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidScore);
        var invalidGradeResult = await _fixture.SendAsync(Grade(11, "Unknown", "Other"), saveFails: new InvalidOperationException());
        invalidGradeResult.ShouldContainError(AttendanceSheetErrorCodes.InvalidScore);
        invalidGradeResult.ShouldContainError(AttendanceSheetErrorCodes.InvalidMotive);
        invalidGradeResult.ShouldContainError(AttendanceSheetErrorCodes.MissingComment);
        var lowGradeResult = await _fixture.SendAsync(Grade(5, "Unknown"), saveFails: new InvalidOperationException());
        lowGradeResult.ShouldContainError(AttendanceSheetErrorCodes.InvalidMotive);
        lowGradeResult.ShouldContainError(AttendanceSheetErrorCodes.MissingComment);
        var row = (await _fixture.GetEvaluationsAsync(session))!.Entries.Should().ContainSingle().Which;
        row.Score.Should().Be(8);
        row.Average.Should().Be(8m);
        row.IsProvisional.Should().BeTrue();

        _fixture.SignInAsAnotherTrainer();
        (await _fixture.GetEvaluationsAsync(session)).Should().BeNull();
        (await _fixture.SendAsync(Grade(9))).ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.SendAsync(Grade(11))).ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>
    /// An exclusion keeps the participant's name and mark on the sheet, and their grade in the
    /// evaluations (ENR-44, ATT-22, EVA-03).
    /// </summary>
    [Fact]
    public async Task Exclusion_KeepsTheParticipantOnTheSheetAndInTheEvaluations()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var enrollment = (await _fixture.GetAttendanceSheetAsync(session, day))!.Entries.Single().EnrollmentId;
        (await MarkAsync(session, day, enrollment, "Present")).ShouldBeSuccess();
        (await _fixture.SendAsync(new EvaluateParticipantCommand
        {
            TrainingSessionId = session,
            TrainingOccurrenceId = day,
            EnrollmentId = enrollment,
            Score = 10
        })).ShouldBeSuccess();
        var graded = (await _fixture.GetEvaluationsAsync(session))!;

        (await _fixture.SendAsync(new ExcludeEnrollmentCommand
        {
            TrainingSessionId = session,
            EnrollmentId = enrollment,
            Motive = "Theft",
            Explanation = "Explained in person"
        })).ShouldBeSuccess();

        var entry = (await _fixture.GetAttendanceSheetAsync(session, day))!.Entries.Single();
        entry.Firstname.Should().Be("Ada");
        entry.Lastname.Should().Be("Lovelace");
        entry.Mark.Should().Be("Present");
        var register = (await _fixture.GetEvaluationsAsync(session))!;
        register.Entries.Should().ContainSingle().Which.Score.Should().Be(10);
        register.Entries.Should().BeEquivalentTo(graded.Entries);
    }

    /// <summary>The shared projection reports the window and both histories to the sheet's trainer.</summary>
    [Fact]
    public async Task Observe_RecordsAnAbsenceWithoutAGradeAndRejectsLateWrites()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var sheet = (await _fixture.GetAttendanceSheetAsync(session, day))!;
        var enrollment = sheet.Entries.Single().EnrollmentId;
        var observation = new RecordAttendanceObservationCommand
        {
            TrainingSessionId = session,
            TrainingOccurrenceId = day,
            EnrollmentId = enrollment,
            Text = "  Absent again  "
        };
        (await _fixture.SendAsync(observation, saveFails: new InvalidOperationException()))
            .ShouldContainError(AttendanceSheetErrorCodes.MarkRequired);
        (await MarkAsync(session, day, enrollment, "Late")).ShouldBeSuccess();
        (await MarkAsync(session, day, enrollment, "Absent")).ShouldBeSuccess();
        (await _fixture.SendAsync(observation)).ShouldBeSuccess();

        _fixture.Now = sheet.RecordingClosesAt;
        (await _fixture.SendAsync(observation, saveFails: new InvalidOperationException()))
            .ShouldContainError(AttendanceSheetErrorCodes.RecordingClosed);
        var final = (await _fixture.GetAttendanceSheetAsync(session, day))!;
        final.CanRecord.Should().BeFalse();
        var entry = final.Entries.Single();
        var change = entry.Corrections.Should().ContainSingle().Which;
        (change.PreviousMark, change.NewMark, change.IsAdministrative, change.CorrectedAt)
            .Should().Be(("Late", "Absent", false, DuringTheDay));
        var note = entry.Observations.Should().ContainSingle().Which;
        (note.Text, note.RecordedAt).Should().Be(("Absent again", DuringTheDay));
        (await _fixture.GetEvaluationsAsync(session))!.Entries.Should().BeEmpty();
    }

    /// <summary>A lost race saves no history. A successful correction protects the mark against trainer edits.</summary>
    [Fact]
    public async Task CorrectMark_HandlesAConcurrentSaveAndLocksTheCommittedMark()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var enrollment = (await _fixture.GetAttendanceSheetAsync(session, day))!.Entries.Single().EnrollmentId;
        (await MarkAsync(session, day, enrollment, "Present")).ShouldBeSuccess();
        var command = new CorrectAttendanceMarkCommand
        {
            TrainingOccurrenceId = day,
            EnrollmentId = enrollment,
            ExpectedMark = "Present",
            Mark = "Absent",
            Reason = "Incorrect signature"
        };

        var raceResult = await _fixture.SendAsync(command,
            saveFails: new ConcurrencyConflictException("Another request changed the sheet.", new InvalidOperationException()));
        raceResult.ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.SendAsync(command)).ShouldBeSuccess();
        (await MarkAsync(session, day, enrollment, "Late")).ShouldContainError(AttendanceSheetErrorCodes.MarkLocked);

        var entry = (await _fixture.GetAttendanceSheetAsync(session, day))!.Entries.Single();
        entry.IsMarkLocked.Should().BeTrue();
        entry.Mark.Should().Be("Absent");
        var correction = entry.Corrections.Should().ContainSingle().Which;
        (correction.PreviousMark, correction.NewMark, correction.IsAdministrative, correction.CorrectedAt)
            .Should().Be(("Present", "Absent", true, DuringTheDay));
    }

    /// <summary>Correction never opens a missing sheet.</summary>
    [Fact]
    public async Task CorrectMark_WithoutASheet_ReturnsNotFoundWithoutSaving()
    {
        var command = new CorrectAttendanceMarkCommand
        {
            TrainingOccurrenceId = Guid.NewGuid(),
            EnrollmentId = Guid.NewGuid(),
            ExpectedMark = "Present",
            Mark = "Late",
            Reason = "Arrival time confirmed"
        };

        (await _fixture.SendAsync(command, saveFails: new InvalidOperationException())).ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>One unmarked day keeps the second participant below the threshold.</summary>
    [Fact]
    public async Task RepeatedAbsencesAreCountedPerEnrollment()
    {
        var session = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var days = (await _fixture.ReadSessionAsync(session))!.Occurrences.OrderBy(item => item.FirstStart).ToArray();
        var first = days[0].Id.Value;
        var second = days[1].Id.Value;
        var onsite = new EnrollInTrainingSessionCommand { TrainingSessionId = session, Seat = "Onsite" };
        (await _fixture.SendAsync(onsite)).ShouldBeSuccess();
        _fixture.SignInAsAnotherMember();
        var remote = new EnrollInTrainingSessionCommand { TrainingSessionId = session, Seat = "Remote" };
        (await _fixture.SendAsync(remote)).ShouldBeSuccess();

        _fixture.Now = AfterTheDay;
        (await OpenAsync(session, first)).ShouldBeSuccess();
        (await MarkAsync(session, first, onsite.EnrollmentId, "Absent")).ShouldBeSuccess();
        (await CloseAsync(session, first)).ShouldBeSuccess();
        _fixture.Now = AfterTheDay.AddDays(1);
        (await OpenAsync(session, second)).ShouldBeSuccess();
        (await MarkAsync(session, second, onsite.EnrollmentId, "Absent")).ShouldBeSuccess();
        (await MarkAsync(session, second, remote.EnrollmentId, "Absent")).ShouldBeSuccess();
        (await CloseAsync(session, second)).ShouldBeSuccess();

        var sheet = (await _fixture.GetAttendanceSheetAsync(session, second))!;
        sheet.Entries.Where(entry => entry.OfferSupport).Select(entry => entry.EnrollmentId)
            .Should().Equal(onsite.EnrollmentId);
        (await MarkAsync(session, first, onsite.EnrollmentId, "Present")).ShouldBeSuccess();
        (await _fixture.GetAttendanceSheetAsync(session, second))!.Entries.Should().OnlyContain(entry => !entry.OfferSupport);
        _fixture.SignInAsAnotherTrainer();
        (await _fixture.GetAttendanceSheetAsync(session, second)).Should().BeNull();
    }

    private async Task<(Guid Session, Guid Day)> ASessionWithAParticipantAsync()
    {
        var session = await _fixture.APublishedSessionAsync();
        _fixture.NameAccount(_fixture.Member, "Ada", "Lovelace");
        (await _fixture.SendAsync(new EnrollInTrainingSessionCommand { TrainingSessionId = session, Seat = "Onsite" })).ShouldBeSuccess();
        var day = (await _fixture.ReadSessionAsync(session))!.Occurrences.Single().Id.Value;

        return (session, day);
    }

    private Task<Result> OpenAsync(Guid session, Guid day)
        => _fixture.SendAsync(new OpenAttendanceSheetCommand { TrainingSessionId = session, TrainingOccurrenceId = day });

    private Task<Result> MarkAsync(Guid session, Guid day, Guid enrollment, string mark)
        => _fixture.SendAsync(new RecordAttendanceMarkCommand
        {
            TrainingSessionId = session,
            TrainingOccurrenceId = day,
            EnrollmentId = enrollment,
            Mark = mark
        });

    private Task<Result> CloseAsync(Guid session, Guid day)
        => _fixture.SendAsync(new CloseAttendanceSheetCommand { TrainingSessionId = session, TrainingOccurrenceId = day });

    private Task<Result> DeclareAsync(Guid session, Guid day, string cause, string? note = null)
        => _fixture.SendAsync(new DeclareOccurrenceNotGivenCommand
        {
            TrainingSessionId = session,
            TrainingOccurrenceId = day,
            Cause = cause,
            Note = note
        });

    /// <summary>Only the administrator may change the duration counted on a presumed occurrence.</summary>
    [Fact]
    public async Task CorrectTeachingTime_PreservesThePresumptionAndRejectsStaleReviews()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        _fixture.Now = AfterTheDay.AddDays(7);
        await _fixture.PresumeAsync(day);

        var command = new CorrectTaughtMinutesCommand
        {
            TrainingOccurrenceId = day,
            Minutes = 30,
            Reason = "Confirmed by the center"
        };
        (await _fixture.SendAsync(command)).ShouldBeSuccess();
        (await _fixture.SendAsync(command, saveFails: new InvalidOperationException()))
            .ShouldContainError(AttendanceSheetErrorCodes.TeachingRecordChanged);
        var sheet = (await _fixture.GetAttendanceSheetAsync(session, day))!;
        sheet.Outcome!.TaughtMinutes.Should().Be(30);
        sheet.Outcome.Kind.Should().Be("PresumedGiven");

        _fixture.SignInAsAnotherTrainer();
        (await _fixture.SendAsync(new DeclareTaughtMinutesCommand
        {
            TrainingSessionId = session,
            TrainingOccurrenceId = day,
            Minutes = 20
        }, saveFails: new InvalidOperationException())).ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>After the trainer's window, accepting the pending request supplies the first mark. Nothing else does.</summary>
    [Fact]
    public async Task Review_AfterTheRecordingWindow_SuppliesTheMissingMark()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var sheet = (await _fixture.GetAttendanceSheetAsync(session, day))!;
        var enrollment = sheet.Entries.Single().EnrollmentId;
        _fixture.Now = sheet.RecordingClosesAt;
        _fixture.ActingForCenter = true;
        var approve = new DecideAttendanceReviewCommand
        {
            TrainingOccurrenceId = day,
            EnrollmentId = enrollment,
            ExpectedMark = "NotRecorded",
            ExpectedMarkRevision = 0,
            Appeal = false,
            RequestedAt = _fixture.Now,
            Accepted = true,
            Reason = "Signed register"
        };
        (await _fixture.SendAsync(approve, saveFails: new InvalidOperationException())).ShouldContainError(ErrorCodes.NotFound);

        _fixture.ActingForCenter = false;
        (await _fixture.SendAsync(new RequestAttendanceReviewCommand
        {
            TrainingOccurrenceId = day,
            EnrollmentId = enrollment,
            RequestedMark = "Present",
            Appeal = false
        })).ShouldBeSuccess();
        _fixture.ActingForCenter = true;
        (await _fixture.GetPendingReviewsAsync()).Items.Single().CanApprove.Should().BeTrue();
        (await _fixture.SendAsync(approve, saveFails: new ConcurrencyConflictException("Sheet changed.", new InvalidOperationException())))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.GetPendingReviewsAsync()).Items.Should().ContainSingle("a lost race leaves the request pending");
        (await _fixture.SendAsync(approve)).ShouldBeSuccess();

        (await _fixture.GetPendingReviewsAsync()).Items.Should().BeEmpty();
        _fixture.ActingForCenter = false;
        var entry = (await _fixture.GetAttendanceSheetAsync(session, day))!.Entries.Single();
        entry.Mark.Should().Be("Present");
        entry.Corrections.Single().PreviousMark.Should().Be("NotRecorded");
    }

    /// <summary>Refusing a stale or duplicate request saves neither a mark nor a decision.</summary>
    [Fact]
    public async Task Review_RejectsStaleEvidenceAndAllowsAppeal()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var enrollment = (await _fixture.GetAttendanceSheetAsync(session, day))!.Entries.Single().EnrollmentId;
        _fixture.Now = DuringTheDay.AddDays(1);
        var challenge = new RequestAttendanceReviewCommand
        {
            TrainingOccurrenceId = day,
            EnrollmentId = enrollment,
            RequestedMark = "Present",
            Appeal = false
        };
        (await _fixture.SendAsync(challenge)).ShouldBeSuccess();
        (await _fixture.SendAsync(challenge, saveFails: new InvalidOperationException()))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.GetPendingReviewsAsync()).Items.Should().BeEmpty();
        _fixture.ActingForCenter = true;
        var pending = (await _fixture.GetPendingReviewsAsync()).Items.Single();
        pending.CanApprove.Should().BeFalse();
        _fixture.ActingForCenter = false;
        (await MarkAsync(session, day, enrollment, "Late")).ShouldBeSuccess();

        DecideAttendanceReviewCommand Reject(string expected) => new()
        {
            TrainingOccurrenceId = day,
            EnrollmentId = enrollment,
            ExpectedMark = expected,
            ExpectedMarkRevision = pending.MarkRevision,
            RequestedAt = pending.RequestedAt,
            Appeal = false,
            Accepted = false
        };

        (await _fixture.SendAsync(Reject("Late"))).ShouldContainError(ErrorCodes.NotFound);
        _fixture.ActingForCenter = true;
        (await _fixture.SendAsync(Reject(pending.CurrentMark))).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.SendAsync(Reject("Late"))).ShouldBeSuccess();
        (await _fixture.GetPendingReviewsAsync()).Items.Should().BeEmpty();
        _fixture.ActingForCenter = false;
        var receipt = (await _fixture.GetEnrollmentAsync(enrollment))!.AttendanceReviews.Single();
        receipt.Accepted.Should().BeFalse();
        receipt.CurrentMark.Should().Be("Late");
        receipt.CanRequest.Should().BeTrue();
    }

    /// <summary>Both surfaces read the revised total and stale evidence never reaches the save.</summary>
    [Fact]
    public async Task RecordTime_RecalculatesAfterAnAdministrativeCorrection()
    {
        var (session, day) = await ASessionWithAParticipantAsync();
        _fixture.Now = AfterTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var sheet = (await _fixture.GetAttendanceSheetAsync(session, day))!;
        var enrollment = sheet.Entries.Single().EnrollmentId;
        (await MarkAsync(session, day, enrollment, "Late")).ShouldBeSuccess();
        var request = new AttendanceTimeRequest
        {
            ExpectedRevision = 0,
            Visits = [new() { From = sheet.StartsAt.AddMinutes(20), Until = sheet.EndsAt.AddMinutes(-30) }],
            ActualEnd = sheet.EndsAt
        };

        (await _fixture.SendAsync(new RecordAttendanceTimeCommand
        {
            TrainingSessionId = session,
            TrainingOccurrenceId = day,
            EnrollmentId = enrollment,
            Time = request
        })).ShouldBeSuccess();
        (await _fixture.GetAttendanceSheetAsync(session, day))!.Entries.Single().AttendedMinutes.Should().BeNull();
        _fixture.Now = sheet.RecordingClosesAt;
        var correction = new CorrectAttendanceTimeRequest
        {
            Reason = "Verified the break",
            Time = new AttendanceTimeRequest
            {
                ExpectedRevision = 1,
                Visits = request.Visits,
                Breaks = [new() { From = sheet.StartsAt.AddMinutes(60), Until = sheet.StartsAt.AddMinutes(75) }],
                ActualEnd = sheet.EndsAt
            }
        };
        (await _fixture.SendAsync(new CorrectAttendanceTimeCommand
        {
            TrainingOccurrenceId = day,
            EnrollmentId = enrollment,
            Time = correction
        })).ShouldBeSuccess();
        (await _fixture.SendAsync(new CorrectAttendanceTimeCommand
        {
            TrainingOccurrenceId = day,
            EnrollmentId = enrollment,
            Time = correction
        }, saveFails: new InvalidOperationException())).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        var revised = (await _fixture.GetAttendanceSheetAsync(session, day))!.Entries.Single();
        revised.AttendedMinutes.Should().Be(115);
        revised.Times.Select(time => time.IsAdministrative).Should().Equal(false, true);
    }
}
