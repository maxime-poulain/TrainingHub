namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// The administration removed an answer to a feedback survey. It names neither the author nor what they wrote: whoever
/// delivers the warning reads them (ADR 0222).
/// </summary>
/// <param name="RemovedAnswerId">The answer removed.</param>
public sealed record AnswerRemovedIntegrationEvent(Guid RemovedAnswerId) : IntegrationEvent;
