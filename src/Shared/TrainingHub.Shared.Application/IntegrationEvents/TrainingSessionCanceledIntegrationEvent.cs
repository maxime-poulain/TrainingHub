namespace TrainingHub.Shared.Application.IntegrationEvents;

/// <summary>
/// A published training session was called off — the fact, as Scheduling publishes it to consumers
/// outside the transaction that decided it.
/// </summary>
/// <remarks>
/// Scheduling's first fact, staged in Scheduling's own outbox by the save that canceled the session
/// (ADR 0132). Its participants are told, and so is the trainer when the decision was not theirs.
/// So is each colleague who was still to teach one of its classes (NOT-55).
/// <para>
/// The cause travels with the fact because it is part of it, and it is what the notices read. The
/// note the trainer may have written does not: it is confidential, and a notice reads the cause and
/// nothing else. Neither do the participants or the colleagues: who is enrolled, and who
/// was to teach which class, is answered where the notice is sent, as an address is (ADR 0056).
/// </para>
/// </remarks>
/// <param name="TrainingSessionId">The identifier of the canceled session.</param>
/// <param name="TrainingId">The training the session was planned for.</param>
/// <param name="TrainerId">The catalog trainer who was to deliver it (ADR 0120).</param>
/// <param name="Cause">The name of the cancellation cause, such as <c>TrainerUnavailable</c> or <c>BelowMinimum</c>.</param>
/// <param name="CanceledByTheSystem">Whether the system called it off rather than the trainer.</param>
/// <param name="StartsAt">When its first day was to begin.</param>
public sealed record TrainingSessionCanceledIntegrationEvent(
    Guid TrainingSessionId,
    Guid TrainingId,
    Guid TrainerId,
    string Cause,
    bool CanceledByTheSystem,
    DateTimeOffset StartsAt) : IntegrationEvent;
