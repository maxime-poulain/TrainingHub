using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// A training session and the calendar of its trainer, the pair the planning service changes as
/// one (ADR 0117).
/// </summary>
/// <param name="Session">The session.</param>
/// <param name="Calendar">The calendar of the session's trainer.</param>
public sealed record PlannedSession(TrainingSession Session, TrainerCalendar Calendar);
