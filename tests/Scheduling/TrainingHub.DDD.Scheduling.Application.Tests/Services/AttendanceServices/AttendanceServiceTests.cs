using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Changes;
using AwesomeAssertions;
using TrainingHub.DDD.Scheduling.Application.Services.AttendanceServices;
using TrainingHub.DDD.Scheduling.Application.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.AttendanceServices;

/// <summary>
/// A trainer taking the attendance sheet of a day through <see cref="AttendanceApplicationService"/>,
/// each fact judged on what a second session reads back (ADR 0145).
/// </summary>
/// <remarks>
/// The ready session holds one day, <see cref="TrainingSessionServiceTestFixture.SessionDay"/>, from
/// 9:00 to 12:00 in Brussels, which is 08:00 to 11:00 UTC in March.
/// </remarks>
public sealed class AttendanceServiceTests : IAsyncLifetime
{
    private static readonly DateTimeOffset DuringTheDay = new(2027, 3, 15, 9, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset AfterTheDay = new(2027, 3, 15, 12, 0, 0, TimeSpan.Zero);

    private TrainingSessionServiceTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionServiceTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// Once the day has started the trainer opens its sheet, which lists whoever holds a seat, named
    /// from their account, with no mark yet and no outcome; opening it again changes nothing.
    /// </summary>
    [Fact]
    public async Task OpenSheet_OnceTheDayStarted_ListsTheParticipantsByName_AndIsIdempotent()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = DuringTheDay;

        (await OpenAsync(session, day)).ShouldBeSuccess();
        (await OpenAsync(session, day)).ShouldBeSuccess();

        var sheet = (await GetAsync(session, day)).ShouldBeSuccess();
        sheet.Outcome.Should().BeNull();
        var entry = sheet.Entries.Should().ContainSingle().Which;
        (entry.Firstname, entry.Lastname, entry.Seat, entry.Mark).Should().Be(("Ada", "Lovelace", "Onsite", "NotRecorded"));
    }

    /// <summary>
    /// The sheet of a day that has not started is refused, and nothing is stored.
    /// </summary>
    [Fact]
    public async Task OpenSheet_BeforeTheDayStarts_IsRefused()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");

        var result = await OpenAsync(session, day);

        result.ShouldBeFailure().Should().Contain(error => error.ErrorCode == AttendanceSheetErrorCodes.NotStarted);
        (await GetAsync(session, day)).ShouldBeFailure().Should().Contain(error => error.ErrorCode == ErrorCodes.NotFound);
    }

    /// <summary>
    /// The fixture saves without cancellation handlers, reproducing a cancellation before sheets existed.
    /// The trainer cannot turn the missing outcome into a presumption by opening the sheet later.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OpenSheet_AfterCancellation_DoesNotRecreateAMissingSheet(bool canceledAtFirstStart)
    {
        var session = (await _fixture.APublishedSessionOverTwoDaysAsync()).Id;
        var days = (await _fixture.ReadSessionAsync(session))!.Occurrences.OrderBy(item => item.FirstStart).ToArray();
        var day = days[0].Id.Value;
        _fixture.Now = canceledAtFirstStart ? days[0].FirstStart : AfterTheDay;
        (await _fixture.RunAsync(service => service.CancelAsync(
            session, new TrainingSessionCancellationRequest { Cause = "TrainerUnavailable" }))).ShouldBeSuccess();
        _fixture.Now = AfterTheDay.AddDays(10);

        (await OpenAsync(session, day)).ShouldContainError(TrainingSessionErrorCodes.Canceled);
        (await GetAsync(session, day)).ShouldContainError(ErrorCodes.NotFound);

        (await OpenAsync(session, days[1].Id.Value)).ShouldContainError(AttendanceSheetErrorCodes.OccurrenceNotHeld);

        _fixture.SignInAsAnotherTrainer();
        (await OpenAsync(session, day)).ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>
    /// A mark replaces the previous one, and a mark nobody takes is refused with the sheet's own code.
    /// </summary>
    [Fact]
    public async Task RecordMark_ReplacesThePreviousOne_AndRefusesAnUnknownMark()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var enrollment = (await GetAsync(session, day)).ShouldBeSuccess().Entries.Single().EnrollmentId;

        (await MarkAsync(session, day, enrollment, "Late")).ShouldBeSuccess();
        (await MarkAsync(session, day, enrollment, "Present")).ShouldBeSuccess();
        var markResult = await MarkAsync(session, day, enrollment, "Sleeping");

        markResult.ShouldBeFailure().Should().Contain(error => error.ErrorCode == AttendanceSheetErrorCodes.UnknownMark);
        (await GetAsync(session, day)).ShouldBeSuccess().Entries.Single().Mark.Should().Be("Present");
    }

    /// <summary>
    /// The sheet is closed once the day has ended, never before, and a day has one outcome only.
    /// </summary>
    [Fact]
    public async Task CloseSheet_AttestsTheDayOnceItEnded_AndOnlyOnce()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();

        (await CloseAsync(session, day)).ShouldBeFailure().Should().Contain(error => error.ErrorCode == AttendanceSheetErrorCodes.NotOver);
        _fixture.Now = AfterTheDay;
        (await CloseAsync(session, day)).ShouldBeSuccess();
        var secondCloseResult = await CloseAsync(session, day);

        secondCloseResult.ShouldBeFailure().Should().Contain(error => error.ErrorCode == AttendanceSheetErrorCodes.AlreadyHasOutcome);
        var outcome = (await GetAsync(session, day)).ShouldBeSuccess().Outcome!;
        outcome.Kind.Should().Be(OccurrenceOutcome.GivenName);
        outcome.RecordedAt.Should().Be(AfterTheDay);
    }

    /// <summary>
    /// A day not given keeps its cause and its note, and the note is the trainer's to read.
    /// </summary>
    [Fact]
    public async Task DeclareOccurrenceNotGiven_KeepsTheCause_AndTheNote()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = AfterTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();

        (await DeclareAsync(session, day, "Sick leave of nobody")).ShouldBeFailure()
            .Should().Contain(error => error.ErrorCode == AttendanceSheetErrorCodes.UnknownCause);
        (await DeclareAsync(session, day, "VenueUnavailable", "  The pipes burst.  ")).ShouldBeSuccess();

        var outcome = (await GetAsync(session, day)).ShouldBeSuccess().Outcome!;
        (outcome.Kind, outcome.Cause, outcome.Note).Should().Be((OccurrenceOutcome.NotGivenName, "VenueUnavailable", "The pipes burst."));
    }

    /// <summary>
    /// A blank note is no note, and a note too long is refused.
    /// </summary>
    [Fact]
    public async Task DeclareOccurrenceNotGiven_TakesABlankNoteForNone_AndRefusesALongOne()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = AfterTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();

        (await DeclareAsync(session, day, "Other", new string('x', 501))).ShouldBeFailure();
        (await DeclareAsync(session, day, "Other", "   ")).ShouldBeSuccess();

        (await GetAsync(session, day)).ShouldBeSuccess().Outcome!.Note.Should().BeNull();
    }

    /// <summary>
    /// Another trainer meets a session, an occurrence and a sheet that do not exist: every use case
    /// answers not found, whatever the intruder asks for (ADR 0122).
    /// </summary>
    [Fact]
    public async Task AnotherTrainer_FindsNothing_ThroughAnyUseCase()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var enrollment = (await GetAsync(session, day)).ShouldBeSuccess().Entries.Single().EnrollmentId;
        _fixture.SignInAsAnotherTrainer();

        var answers = new[]
        {
            await OpenAsync(session, day),
            await MarkAsync(session, day, enrollment, "Present"),
            await _fixture.RunAttendanceAsync(service => service.RecordObservationAsync(
                session, day, enrollment, new AttendanceObservationRequest { Text = "Absent" })),
            await CloseAsync(session, day),
            await DeclareAsync(session, day, "Other"),
            (await GetAsync(session, day)).Match(_ => Result.Success(), Result.Failure)
        };

        answers.Should().AllSatisfy(answer =>
            answer.ShouldBeFailure().Should().ContainSingle(error => error.ErrorCode == ErrorCodes.NotFound));
    }

    /// <summary>
    /// An occurrence the session does not have is not found either, for its own trainer.
    /// </summary>
    [Fact]
    public async Task AnOccurrenceTheSessionDoesNotHave_IsNotFound()
    {
        var (session, _) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = DuringTheDay;

        (await OpenAsync(session, Guid.NewGuid())).ShouldBeFailure()
            .Should().ContainSingle(error => error.ErrorCode == ErrorCodes.NotFound);
    }

    /// <summary>
    /// A request that lost its race to another one answers a conflict, not a failure of the server.
    /// </summary>
    [Fact]
    public async Task ARaceLost_AnswersAConcurrencyConflict()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = AfterTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();

        var result = await _fixture.RunAttendanceAsync(
            service => service.CloseSheetAsync(session, day),
            saveFails: new ConcurrencyConflictException("Another request changed the sheet.", new InvalidOperationException()));

        result.ShouldBeFailure().Should().Contain(error => error.ErrorCode == ErrorCodes.ConcurrencyConflict);
    }

    /// <summary>Read the amended grade after completion and reject a late write without saving.</summary>
    [Fact]
    public async Task Evaluate_RefusesInvalidChangesAndReadsTheLatestGrade()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var enrollment = (await GetAsync(session, day)).ShouldBeSuccess().Entries.Single().EnrollmentId;
        (await MarkAsync(session, day, enrollment, "Late")).ShouldBeSuccess();
        (await _fixture.RunAttendanceAsync(service => service.EvaluateAsync(session, day, enrollment,
            new EvaluationRequest { Score = 2, Comment = "Review" }))).ShouldBeSuccess();
        _fixture.Now = AfterTheDay;
        (await CloseAsync(session, day)).ShouldBeSuccess();
        await _fixture.CompleteAsync(session);
        (await _fixture.RunAttendanceAsync(service => service.EvaluateAsync(session, day, enrollment,
            new EvaluationRequest { Score = 6 }))).ShouldBeSuccess();

        var register = (await _fixture.RunAttendanceAsync(service => service.GetEvaluationsAsync(session))).ShouldBeSuccess();
        var row = register.Entries.Should().ContainSingle().Which;
        row.Score.Should().Be(6);
        row.GradeCount.Should().Be(1);
        row.CanEvaluate.Should().BeTrue();
        _fixture.Now = row.Deadline;
        (await _fixture.RunAttendanceAsync(service => service.EvaluateAsync(session, day, enrollment,
            new EvaluationRequest { Score = 9 }), saveFails: new InvalidOperationException()))
            .ShouldContainError(AttendanceSheetErrorCodes.EvaluationClosed);
        (await _fixture.RunAttendanceAsync(service => service.EvaluateAsync(session, day, enrollment,
            new EvaluationRequest { Score = 11 }), saveFails: new InvalidOperationException()))
            .ShouldContainError(AttendanceSheetErrorCodes.InvalidScore);
        var final = (await _fixture.RunAttendanceAsync(service => service.GetEvaluationsAsync(session))).ShouldBeSuccess();
        final.Entries.Single().Average.Should().Be(6m);
        final.Entries.Single().IsProvisional.Should().BeFalse();
    }

    /// <summary>
    /// An exclusion keeps the participant's name and mark on the sheet, and their grade in the
    /// evaluations (ENR-44, ATT-22, EVA-03).
    /// </summary>
    [Fact]
    public async Task Exclusion_KeepsTheParticipantOnTheSheetAndInTheEvaluations()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var enrollment = (await GetAsync(session, day)).ShouldBeSuccess().Entries.Single().EnrollmentId;
        (await MarkAsync(session, day, enrollment, "Present")).ShouldBeSuccess();
        (await _fixture.RunAttendanceAsync(service => service.EvaluateAsync(session, day, enrollment,
            new EvaluationRequest { Score = 10 }))).ShouldBeSuccess();
        var graded = (await _fixture.RunAttendanceAsync(service => service.GetEvaluationsAsync(session))).ShouldBeSuccess();

        (await _fixture.RunAsync(service => service.ExcludeEnrollmentAsync(
            session, enrollment, "Theft", "Explained in person"))).ShouldBeSuccess();

        var entry = (await GetAsync(session, day)).ShouldBeSuccess().Entries.Single();
        entry.Firstname.Should().Be("Ada");
        entry.Lastname.Should().Be("Lovelace");
        entry.Mark.Should().Be("Present");
        var register = (await _fixture.RunAttendanceAsync(service => service.GetEvaluationsAsync(session))).ShouldBeSuccess();
        register.Entries.Should().ContainSingle().Which.Score.Should().Be(10);
        register.Entries.Should().BeEquivalentTo(graded.Entries);
    }

    /// <summary>Correcting to absent removes even an extreme grade from every visible calculation.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public async Task Correction_AfterCompletion_ExcludesAndRestoresTheGrade(int score)
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = AfterTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        (await CloseAsync(session, day)).ShouldBeSuccess();
        await _fixture.CompleteAsync(session);
        var sheet = (await GetAsync(session, day)).ShouldBeSuccess();
        sheet.CanRecord.Should().BeTrue();
        sheet.RecordingClosesAt.Should().Be(sheet.EndsAt.AddDays(7));
        var enrollment = sheet.Entries.Single().EnrollmentId;
        (await MarkAsync(session, day, enrollment, "Present")).ShouldBeSuccess();
        (await _fixture.RunAttendanceAsync(service => service.EvaluateAsync(session, day, enrollment,
            new EvaluationRequest { Score = score, Comment = "Review" }))).ShouldBeSuccess();

        (await MarkAsync(session, day, enrollment, "Absent")).ShouldBeSuccess();
        (await _fixture.RunAttendanceAsync(service => service.RecordObservationAsync(session, day, enrollment,
            new AttendanceObservationRequest { Text = "Second absence" }))).ShouldBeSuccess();
        var register = (await _fixture.RunAttendanceAsync(service => service.GetEvaluationsAsync(session))).ShouldBeSuccess();
        register.Entries.Should().BeEmpty();

        _fixture.Now = sheet.RecordingClosesAt.AddTicks(-1);
        (await MarkAsync(session, day, enrollment, "Late")).ShouldBeSuccess();
        var restored = (await _fixture.RunAttendanceAsync(service => service.GetEvaluationsAsync(session))).ShouldBeSuccess();
        restored.Entries.Single().Average.Should().Be(score);
        var line = (await GetAsync(session, day)).ShouldBeSuccess().Entries.Single();
        line.Corrections.Select(change => change.NewMark).Should().Equal("Absent", "Late");
        line.Observations.Single().Text.Should().Be("Second absence");

        _fixture.Now = sheet.RecordingClosesAt;
        (await _fixture.RunAttendanceAsync(service => service.RecordMarkAsync(session, day, enrollment,
            new AttendanceMarkRequest { Mark = "Absent" }), saveFails: new InvalidOperationException()))
            .ShouldContainError(AttendanceSheetErrorCodes.RecordingClosed);
    }

    /// <summary>The administrator corrects the mark at the trainer's deadline, retaining the audit data.</summary>
    [Fact]
    public async Task CorrectMark_AtTheTrainerDeadline_UsesTheAdministratorAndServerClock()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var sheet = (await GetAsync(session, day)).ShouldBeSuccess();
        var enrollment = sheet.Entries.Single().EnrollmentId;
        (await MarkAsync(session, day, enrollment, "Absent")).ShouldBeSuccess();
        _fixture.Now = sheet.RecordingClosesAt;
        var request = new AttendanceCorrectionRequest { ExpectedMark = "Absent", Mark = "Late", Reason = "  Signed register  " };

        (await _fixture.CorrectMarkAsync(day, enrollment, request)).ShouldBeSuccess();

        var entry = (await _fixture.ReadSheetAsync(day))!.Entries.Single();
        entry.Mark.Should().Be(AttendanceMark.Late);
        var correction = entry.Corrections.Should().ContainSingle().Which;
        correction.Author.Should().Be(_fixture.Administrator);
        correction.CorrectedAt.Should().Be(sheet.RecordingClosesAt);
        correction.Reason!.Text.Should().Be("Signed register");
        (await _fixture.CorrectMarkAsync(day, enrollment, request, saveFails: new InvalidOperationException()))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    /// <summary>Invalid input reports all independent errors and never reaches the unit of work.</summary>
    [Fact]
    public async Task CorrectMark_CollectsMarkAndReasonErrorsWithoutSaving()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var enrollment = (await GetAsync(session, day)).ShouldBeSuccess().Entries.Single().EnrollmentId;
        var request = new AttendanceCorrectionRequest { ExpectedMark = "Unknown", Mark = "NotRecorded", Reason = "  " };

        var result = await _fixture.CorrectMarkAsync(day, enrollment, request, saveFails: new InvalidOperationException());

        ErrorCode[] expectedErrors =
        [
            AttendanceSheetErrorCodes.UnknownMark,
            AttendanceSheetErrorCodes.UnknownMark,
            AttendanceSheetErrorCodes.InvalidCorrectionReason
        ];
        result.ShouldBeFailure().Select(error => error.ErrorCode).Should().BeEquivalentTo(expectedErrors);
        (await _fixture.ReadSheetAsync(day))!.Entries.Single().Corrections.Should().BeEmpty();
    }

    /// <summary>A mark on a day that was never given cannot trigger a support prompt.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyTheSecondDeliveredAbsenceOffersSupport(bool firstWasGiven)
    {
        var session = (await _fixture.APublishedSessionOverTwoDaysAsync()).Id;
        var days = (await _fixture.ReadSessionAsync(session))!.Occurrences.OrderBy(item => item.FirstStart).ToArray();
        var first = days[0].Id.Value;
        var second = days[1].Id.Value;
        var enrollment = (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(
            new EnrollmentRequest { TrainingSessionId = session, Seat = "Onsite" }))).ShouldBeSuccess();

        _fixture.Now = AfterTheDay;
        (await OpenAsync(session, first)).ShouldBeSuccess();
        (await MarkAsync(session, first, enrollment, "Absent")).ShouldBeSuccess();
        (firstWasGiven ? await CloseAsync(session, first) : await DeclareAsync(session, first, "VenueUnavailable"))
            .ShouldBeSuccess();

        _fixture.Now = AfterTheDay.AddDays(1);
        (await OpenAsync(session, second)).ShouldBeSuccess();
        (await MarkAsync(session, second, enrollment, "Absent")).ShouldBeSuccess();
        (await GetAsync(session, second)).ShouldBeSuccess().Entries.Single().OfferSupport.Should().BeFalse();
        (await CloseAsync(session, second)).ShouldBeSuccess();

        (await GetAsync(session, first)).ShouldBeSuccess().Entries.Single().OfferSupport.Should().BeFalse();
        (await GetAsync(session, second)).ShouldBeSuccess().Entries.Single().OfferSupport.Should().Be(firstWasGiven);
        (await MarkAsync(session, second, enrollment, "Late")).ShouldBeSuccess();
        (await GetAsync(session, second)).ShouldBeSuccess().Entries.Single().OfferSupport.Should().BeFalse();
    }

    private async Task<(Guid Session, Guid Day)> ASessionWithAParticipantAsync(string firstname, string lastname)
    {
        var session = await _fixture.APublishedSessionAsync();
        _fixture.NameAccount(_fixture.Member, firstname, lastname);
        (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(
            new EnrollmentRequest { TrainingSessionId = session.Id, Seat = "Onsite" }))).ShouldBeSuccess();

        return (session.Id, (await _fixture.ReadBackAsync(session.Id)).Occurrences.Single().Id);
    }

    private Task<Result> OpenAsync(Guid session, Guid day)
        => _fixture.RunAttendanceAsync(service => service.OpenSheetAsync(session, day));

    private Task<Result<AttendanceSheetDto>> GetAsync(Guid session, Guid day)
        => _fixture.RunAttendanceAsync(service => service.GetSheetAsync(session, day));

    private Task<Result> MarkAsync(Guid session, Guid day, Guid enrollment, string mark)
        => _fixture.RunAttendanceAsync(service => service.RecordMarkAsync(
            session, day, enrollment, new AttendanceMarkRequest { Mark = mark }));

    private Task<Result> CloseAsync(Guid session, Guid day)
        => _fixture.RunAttendanceAsync(service => service.CloseSheetAsync(session, day));

    private Task<Result> DeclareAsync(Guid session, Guid day, string cause, string? note = null)
        => _fixture.RunAttendanceAsync(service => service.DeclareOccurrenceNotGivenAsync(
            session, day, new OccurrenceNotGivenRequest { Cause = cause, Note = note }));

    /// <summary>Correct a disputed presumption on a sheet with no participant marks.</summary>
    [Fact]
    public async Task CorrectTeachingTime_RequiresAnExistingSheetAndTheReviewedValue()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        var request = new CorrectTaughtMinutesRequest { Minutes = 0, Reason = "  Class did not take place  " };
        (await _fixture.CorrectMinutesAsync(day, request, new InvalidOperationException())).ShouldContainError(ErrorCodes.NotFound);
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        _fixture.Now = AfterTheDay.AddDays(7);
        await _fixture.PresumeAsync(day);
        (await _fixture.RunAttendanceAsync(service => service.DeclareTaughtMinutesAsync(session, day,
            new DeclareTaughtMinutesRequest { Minutes = 20 }), saveFails: new InvalidOperationException()))
            .ShouldContainError(AttendanceSheetErrorCodes.NotInterrupted);

        (await _fixture.CorrectMinutesAsync(day, request)).ShouldBeSuccess();
        (await _fixture.CorrectMinutesAsync(day, request, new InvalidOperationException()))
            .ShouldContainError(AttendanceSheetErrorCodes.TeachingRecordChanged);

        var sheet = (await GetAsync(session, day)).ShouldBeSuccess();
        sheet.Outcome!.TaughtMinutes.Should().Be(0);
        sheet.Outcome.Kind.Should().Be("PresumedGiven");
        sheet.Entries.Single().Mark.Should().Be("NotRecorded");
        var record = (await _fixture.ReadSheetAsync(day))!.Outcome!.TeachingRecords.Single();
        record.AuthorId.Should().Be(_fixture.Administrator);
        record.Reason!.Text.Should().Be("Class did not take place");
    }

    /// <summary>Collect all invalid review fields after checking access and before saving.</summary>
    [Fact]
    public async Task Review_ReportsMarkRevisionAndReasonErrorsWithoutSaving()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var enrollment = (await GetAsync(session, day)).ShouldBeSuccess().Entries.Single().EnrollmentId;
        var decision = new AttendanceDecisionRequest(_fixture.Now, false, "Unknown", -1, true, "  ");

        Task<Result> DecideAsync() => _fixture.RunAttendanceAsync(
            service => service.DecideAttendanceReviewAsync(enrollment, day, decision),
            saveFails: new InvalidOperationException());

        (await DecideAsync()).ShouldBeFailure().Should().ContainSingle(error => error.ErrorCode == ErrorCodes.NotFound);
        _fixture.ActingForCenter = true;
        var result = await DecideAsync();
        ErrorCode[] expectedErrors =
        [
            AttendanceSheetErrorCodes.UnknownMark,
            AttendanceSheetErrorCodes.InvalidReview,
            AttendanceSheetErrorCodes.InvalidCorrectionReason
        ];
        result.ShouldBeFailure().Select(error => error.ErrorCode).Should().BeEquivalentTo(expectedErrors);
    }

    /// <summary>After the trainer's window, accepting the pending request supplies the first mark. Nothing else does.</summary>
    [Fact]
    public async Task Review_AfterTheRecordingWindow_SuppliesTheMissingMark()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var sheet = (await GetAsync(session, day)).ShouldBeSuccess();
        var enrollment = sheet.Entries.Single().EnrollmentId;
        _fixture.Now = sheet.RecordingClosesAt;
        _fixture.ActingForCenter = true;
        var approve = new AttendanceDecisionRequest(_fixture.Now, false, "NotRecorded", 0, true, "Signed register");
        Task<Result> DecideAsync(Exception? saveFails = null)
            => _fixture.RunAttendanceAsync(service => service.DecideAttendanceReviewAsync(enrollment, day, approve), saveFails: saveFails);
        (await DecideAsync(new InvalidOperationException())).ShouldContainError(ErrorCodes.NotFound);

        _fixture.ActingForCenter = false;
        (await _fixture.RunAsMemberAsync(service => service.RequestAttendanceReviewAsync(enrollment, day,
            new AttendanceReviewRequest("Present", false)))).ShouldBeSuccess();
        _fixture.ActingForCenter = true;
        (await _fixture.RunAttendanceAsync(service => service.GetPendingReviewsAsync(new PageRequest())))
            .Items.Single().CanApprove.Should().BeTrue();
        (await DecideAsync(new ConcurrencyConflictException("Sheet changed.", new InvalidOperationException())))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.RunAttendanceAsync(service => service.GetPendingReviewsAsync(new PageRequest())))
            .Items.Should().ContainSingle("a lost race leaves the request pending");
        (await DecideAsync()).ShouldBeSuccess();

        (await _fixture.RunAttendanceAsync(service => service.GetPendingReviewsAsync(new PageRequest()))).Items.Should().BeEmpty();
        _fixture.ActingForCenter = false;
        var entry = (await GetAsync(session, day)).ShouldBeSuccess().Entries.Single();
        entry.Mark.Should().Be("Present");
        entry.Corrections.Single().PreviousMark.Should().Be("NotRecorded");
    }

    /// <summary>A pending review belongs to one participant and can only be decided by the center.</summary>
    [Fact]
    public async Task Review_OnlyAdministrationCanChangeTheEvidence()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var enrollment = (await GetAsync(session, day)).ShouldBeSuccess().Entries.Single().EnrollmentId;
        (await MarkAsync(session, day, enrollment, "Absent")).ShouldBeSuccess();
        _fixture.Now = DuringTheDay.AddDays(1);
        (await CloseAsync(session, day)).ShouldBeSuccess();

        _fixture.NameTraining((await _fixture.ReadBackAsync(session)).TrainingId, "Practical DDD");
        var request = new AttendanceReviewRequest("Late", false);
        (await _fixture.RunAsMemberAsync(service => service.RequestAttendanceReviewAsync(enrollment, day, request)))
            .ShouldBeSuccess();
        var detail = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollment))).ShouldBeSuccess();
        detail.Statement.Should().BeNull();
        detail.AttendanceReviews.Single().CurrentMark.Should().Be("Absent");
        var decision = new AttendanceDecisionRequest(_fixture.Now, false, "Absent", 0, true, "Register");
        (await _fixture.RunAttendanceAsync(service => service.DecideAttendanceReviewAsync(enrollment, day, decision),
            saveFails: new InvalidOperationException())).ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.RunAttendanceAsync(service => service.GetPendingReviewsAsync(new PageRequest()))).Items.Should().BeEmpty();

        _fixture.ActingForCenter = true;
        var page = await _fixture.RunAttendanceAsync(service => service.GetPendingReviewsAsync(new PageRequest()));
        page.Items.Single().Firstname.Should().Be("Ada");
        (await _fixture.RunAttendanceAsync(service => service.DecideAttendanceReviewAsync(enrollment, day, decision)))
            .ShouldBeSuccess();
        _fixture.ActingForCenter = false;
        var reviewed = (await _fixture.RunAsMemberAsync(service => service.GetByIdAsync(enrollment))).ShouldBeSuccess();
        reviewed.AttendanceReviews.Single().Accepted.Should().BeTrue();
        reviewed.Statement!.Occurrences.Single().Mark.Should().Be("Late");
        _fixture.SignInAsAnotherMember();
        (await _fixture.RunAsMemberAsync(service => service.RequestAttendanceReviewAsync(enrollment, day, request)))
            .ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>Both surfaces read the revised total and stale evidence never reaches the save.</summary>
    [Fact]
    public async Task RecordTime_RecalculatesAfterAnAdministrativeCorrection()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = AfterTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var sheet = (await GetAsync(session, day)).ShouldBeSuccess();
        var enrollment = sheet.Entries.Single().EnrollmentId;
        (await MarkAsync(session, day, enrollment, "Late")).ShouldBeSuccess();
        var request = new AttendanceTimeRequest
        {
            ExpectedRevision = 0,
            Visits = [new() { From = sheet.StartsAt.AddMinutes(20), Until = sheet.EndsAt.AddMinutes(-30) }],
            ActualEnd = sheet.EndsAt
        };

        (await _fixture.RunAttendanceAsync(service => service.RecordTimeAsync(session, day, enrollment, request))).ShouldBeSuccess();
        (await GetAsync(session, day)).ShouldBeSuccess().Entries.Single().AttendedMinutes.Should().BeNull();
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
        (await _fixture.CorrectTimeAsync(day, enrollment, correction)).ShouldBeSuccess();
        (await _fixture.CorrectTimeAsync(day, enrollment, correction, saveFails: new InvalidOperationException())).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        var revised = (await GetAsync(session, day)).ShouldBeSuccess().Entries.Single();
        revised.AttendedMinutes.Should().Be(115);
        revised.Times.Select(time => time.IsAdministrative).Should().Equal(false, true);
    }

    /// <summary>Report independent score and motive failures together.</summary>
    [Fact]
    public async Task Evaluate_ReportsBothInvalidScoreAndMotive()
    {
        var (session, day) = await ASessionWithAParticipantAsync("Ada", "Lovelace");
        _fixture.Now = DuringTheDay;
        (await OpenAsync(session, day)).ShouldBeSuccess();
        var enrollment = (await GetAsync(session, day)).ShouldBeSuccess().Entries.Single().EnrollmentId;
        (await MarkAsync(session, day, enrollment, "Late")).ShouldBeSuccess();
        var result = await _fixture.RunAttendanceAsync(service => service.EvaluateAsync(session, day, enrollment,
            new EvaluationRequest { Score = 11, Motives = ["Unknown"] }), saveFails: new InvalidOperationException());
        result.ShouldContainError(AttendanceSheetErrorCodes.InvalidScore);
        result.ShouldContainError(AttendanceSheetErrorCodes.InvalidMotive);
    }
}
