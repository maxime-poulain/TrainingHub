using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetOccurrencePreview;

/// <summary>Previews a repetition against the trainer's current calendar.</summary>
public sealed record GetOccurrencePreviewByTrainingSessionIdQuery(Guid TrainingSessionId, OccurrencePreviewRequest Preview)
    : IQuery<OccurrencePreviewDto?>;
