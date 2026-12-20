using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>The explicit occurrences a trainer confirmed, in the order reviewed.</summary>
public sealed record OccurrenceSelectionRequest(IReadOnlyList<TrainingOccurrencePlanningRequest> Occurrences)
{
    /// <summary>Retains each local conversion result so a refusal keeps its original position.</summary>
    public IReadOnlyList<Result<OccurrenceSchedule>> ResolveSchedules()
        => [.. Occurrences.Select(item => OccurrenceSchedule.CreateInBrusselsTime(item.Day, item.StartsAt, item.EndsAt))];
}
