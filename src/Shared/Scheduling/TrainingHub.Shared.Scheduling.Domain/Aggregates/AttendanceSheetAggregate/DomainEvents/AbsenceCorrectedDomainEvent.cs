using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.DomainEvents;

/// <summary>A participant marked absent turns out to have attended, so nothing is left to make up (ADR 0200).</summary>
/// <param name="EnrollmentId">The enrollment whose mark changed.</param>
/// <param name="TrainingOccurrenceId">The class of the sheet.</param>
public sealed record AbsenceCorrectedDomainEvent(
    EnrollmentId EnrollmentId,
    TrainingOccurrenceId TrainingOccurrenceId) : IDomainEvent;
