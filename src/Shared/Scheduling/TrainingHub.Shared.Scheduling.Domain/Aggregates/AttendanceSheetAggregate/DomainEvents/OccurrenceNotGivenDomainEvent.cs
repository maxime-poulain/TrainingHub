using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.DomainEvents;

/// <summary>A trainer declared that a class was not given, so it made up for no absence (ADR 0200).</summary>
/// <param name="TrainingSessionId">The session of the class.</param>
/// <param name="TrainingOccurrenceId">The class.</param>
public sealed record OccurrenceNotGivenDomainEvent(
    TrainingSessionId TrainingSessionId,
    TrainingOccurrenceId TrainingOccurrenceId) : IDomainEvent;
