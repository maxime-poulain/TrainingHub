namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// A class definitely cannot go ahead at its scheduled time and has no new date yet.
/// </summary>
/// <remarks>
/// Scheduling stages this fact once the postponement is certain, including when a replacement
/// has not accepted by the start. A proposal alone is private. A later date has its own fact.
/// </remarks>
/// <param name="TrainingSessionId">The session whose participants must be warned.</param>
/// <param name="TrainingOccurrenceId">The class that cannot go ahead.</param>
/// <param name="TrainingId">The training whose title identifies the class.</param>
/// <param name="StartsAt">The original start, even if the decision comes at that instant.</param>
public sealed record TrainingOccurrencePostponedIntegrationEvent(
    Guid TrainingSessionId,
    Guid TrainingOccurrenceId,
    Guid TrainingId,
    DateTimeOffset StartsAt) : IntegrationEvent;
