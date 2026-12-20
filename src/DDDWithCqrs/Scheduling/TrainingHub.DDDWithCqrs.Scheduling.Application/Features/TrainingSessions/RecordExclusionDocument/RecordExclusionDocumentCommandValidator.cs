using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RecordExclusionDocument;

/// <summary>Both identifiers must be present. Scheduling owns the business rules.</summary>
public sealed class RecordExclusionDocumentCommandValidator : AbstractValidator<RecordExclusionDocumentCommand>
{
    /// <summary>Checks the session and enrollment identifiers.</summary>
    public RecordExclusionDocumentCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
