using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Close;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectMark;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.DeclareNotGiven;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.GetByOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.EvaluateParticipant;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.GetSessionEvaluations;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Open;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordMark;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordObservation;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Validators;

/// <summary>
/// Every message about an attendance sheet refuses each identifier it carries when empty, and says
/// nothing of a mark, a cause or a note, which the domain parses (ADR 0043, ADR 0046).
/// </summary>
public sealed class AttendanceSheetValidatorTests
{
    /// <summary>A message naming its session and its day is valid.</summary>
    [Fact]
    public async Task Messages_NamingTheirSessionAndTheirDay_AreValid()
    {
        var session = Guid.NewGuid();
        var day = Guid.NewGuid();

        (await new EvaluateParticipantCommandValidator().ValidateAsync(new EvaluateParticipantCommand
        {
            TrainingSessionId = session,
            TrainingOccurrenceId = day,
            EnrollmentId = Guid.NewGuid(),
            Score = 0
        })).IsValid.Should().BeTrue();
        (await new GetEvaluationsByTrainingSessionIdQueryValidator().ValidateAsync(
            new GetEvaluationsByTrainingSessionIdQuery { TrainingSessionId = session })).IsValid.Should().BeTrue();
        (await new OpenAttendanceSheetCommandValidator().ValidateAsync(
            new OpenAttendanceSheetCommand { TrainingSessionId = session, TrainingOccurrenceId = day })).IsValid.Should().BeTrue();
        (await new CloseAttendanceSheetCommandValidator().ValidateAsync(
            new CloseAttendanceSheetCommand { TrainingSessionId = session, TrainingOccurrenceId = day })).IsValid.Should().BeTrue();
        (await new DeclareOccurrenceNotGivenCommandValidator().ValidateAsync(
            new DeclareOccurrenceNotGivenCommand { TrainingSessionId = session, TrainingOccurrenceId = day, Cause = "Anything" })).IsValid.Should().BeTrue();
        (await new RecordAttendanceObservationCommandValidator().ValidateAsync(
            new RecordAttendanceObservationCommand
            {
                TrainingSessionId = session,
                TrainingOccurrenceId = day,
                EnrollmentId = Guid.NewGuid(),
                Text = "Late"
            })).IsValid.Should().BeTrue();
        (await new RecordAttendanceMarkCommandValidator().ValidateAsync(
            new RecordAttendanceMarkCommand
            {
                TrainingSessionId = session,
                TrainingOccurrenceId = day,
                EnrollmentId = Guid.NewGuid(),
                Mark = "Anything"
            })).IsValid.Should().BeTrue();
        (await new GetAttendanceSheetByTrainingOccurrenceIdQueryValidator().ValidateAsync(
            new GetAttendanceSheetByTrainingOccurrenceIdQuery { TrainingSessionId = session, TrainingOccurrenceId = day })).IsValid.Should().BeTrue();
    }

    /// <summary>Only the target identifiers belong to the validator. The domain validates both marks and the reason.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CorrectMark_ValidatesBothIdentifiersOnly(bool missing)
    {
        var command = new CorrectAttendanceMarkCommand
        {
            TrainingOccurrenceId = missing ? Guid.Empty : Guid.NewGuid(),
            EnrollmentId = missing ? Guid.Empty : Guid.NewGuid(),
            ExpectedMark = "Unknown",
            Mark = "NotRecorded",
            Reason = string.Empty
        };

        var result = await new CorrectAttendanceMarkCommandValidator().ValidateAsync(command);

        if (missing)
        {
            result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(
                nameof(CorrectAttendanceMarkCommand.TrainingOccurrenceId), nameof(CorrectAttendanceMarkCommand.EnrollmentId));
        }
        else
        {
            result.Errors.Should().BeEmpty();
        }
    }

    /// <summary>An empty identifier is refused, each by its own error.</summary>
    [Fact]
    public async Task Messages_WithEmptyIdentifiers_HaveAnErrorForEach()
    {
        (await new EvaluateParticipantCommandValidator().ValidateAsync(
            new EvaluateParticipantCommand { Score = 6 })).Errors.Should().HaveCount(3);
        (await new GetEvaluationsByTrainingSessionIdQueryValidator().ValidateAsync(
            new GetEvaluationsByTrainingSessionIdQuery())).Errors.Should().ContainSingle();
        (await new RecordAttendanceObservationCommandValidator().ValidateAsync(
            new RecordAttendanceObservationCommand { Text = "Late" })).Errors.Should().HaveCount(3);
        var result = await new RecordAttendanceMarkCommandValidator().ValidateAsync(new RecordAttendanceMarkCommand { Mark = "Present" });

        result.Errors.Select(error => error.PropertyName).Should().BeEquivalentTo(
            nameof(RecordAttendanceMarkCommand.TrainingSessionId),
            nameof(RecordAttendanceMarkCommand.TrainingOccurrenceId),
            nameof(RecordAttendanceMarkCommand.EnrollmentId));
        (await new OpenAttendanceSheetCommandValidator().ValidateAsync(new OpenAttendanceSheetCommand())).Errors.Should().HaveCount(2);
        (await new CloseAttendanceSheetCommandValidator().ValidateAsync(new CloseAttendanceSheetCommand())).Errors.Should().HaveCount(2);
        (await new DeclareOccurrenceNotGivenCommandValidator().ValidateAsync(new DeclareOccurrenceNotGivenCommand { Cause = "Other" })).Errors.Should().HaveCount(2);
        (await new GetAttendanceSheetByTrainingOccurrenceIdQueryValidator().ValidateAsync(
            new GetAttendanceSheetByTrainingOccurrenceIdQuery())).Errors.Should().HaveCount(2);
    }
}
