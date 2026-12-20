using FluentValidation;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetOccurrencePreview;

/// <summary>Validates the identifier and preview parameters on direct dispatch.</summary>
public sealed class GetOccurrencePreviewByTrainingSessionIdQueryValidator : AbstractValidator<GetOccurrencePreviewByTrainingSessionIdQuery>
{
    /// <summary>Checks the shape. Scheduling judges the requested dates.</summary>
    public GetOccurrencePreviewByTrainingSessionIdQueryValidator()
    {
        RuleFor(query => query.TrainingSessionId).NotEmpty();
        RuleFor(query => query.Preview).Must(preview =>
            preview is { Count: > 0 and <= OccurrenceRepetition.MaximumCount }
            && !string.IsNullOrWhiteSpace(preview.Pattern));
    }
}
