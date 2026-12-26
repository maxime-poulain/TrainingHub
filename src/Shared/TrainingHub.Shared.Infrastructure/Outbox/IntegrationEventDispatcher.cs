using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using TrainingHub.Shared.Application.IntegrationEvents;

namespace TrainingHub.Shared.Infrastructure.Outbox;

/// <summary>
/// Routes a delivered integration event to every <see cref="IIntegrationEventHandler{TEvent}"/>
/// registered for it.
/// </summary>
/// <remarks>
/// A switch over the registered event types, fed by constructor injection, on purpose twice over.
/// The switch: reflection over <c>MakeGenericType</c> — or reusing the messaging library's
/// <c>Publish</c> — would route anything, and "routes anything" is how an in-process bus and a
/// post-commit outbox end up indistinguishable again (ADR 0024's rejected alternative). The
/// injection: the container already knows every consumer of every fact, so the dispatcher asks for
/// them in its constructor like any other dependency instead of going shopping with a service
/// locator. The set of integration events is closed and explicit in
/// <see cref="IntegrationEventTypes"/>; a dispatcher that lists the same events again is not
/// duplication, it is the same decision stated where the routing happens.
/// <para>
/// And since <see cref="IntegrationEvent"/> is a closed record, it is the compiler that holds the
/// switch to that set: there is no default arm, and an event added without a route here is CS8509,
/// a red build, where it used to be an exception thrown by the delivery worker on the first
/// envelope that carried it (ADR 0102).
/// </para>
/// </remarks>
public sealed class IntegrationEventDispatcher(
    IEnumerable<IIntegrationEventHandler<TrainerCreatedIntegrationEvent>> trainerCreatedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainerContactEmailChangedIntegrationEvent>> contactEmailChangedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainerSuspendedIntegrationEvent>> trainerSuspendedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainerReinstatedIntegrationEvent>> trainerReinstatedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainerContactedIntegrationEvent>> trainerContactedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingCreatedIntegrationEvent>> trainingCreatedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingEditedIntegrationEvent>> trainingEditedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingTransferredIntegrationEvent>> trainingTransferredConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingPublishedIntegrationEvent>> trainingPublishedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingUnpublishedIntegrationEvent>> trainingUnpublishedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingWithheldIntegrationEvent>> trainingWithheldConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingDeletedIntegrationEvent>> trainingDeletedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainerDeletedIntegrationEvent>> trainerDeletedConsumers,
    IEnumerable<IIntegrationEventHandler<PasswordResetRequestedIntegrationEvent>> passwordResetRequestedConsumers,
    IEnumerable<IIntegrationEventHandler<EmailVerificationRequestedIntegrationEvent>> emailVerificationRequestedConsumers,
    IEnumerable<IIntegrationEventHandler<PasswordChangedIntegrationEvent>> passwordChangedConsumers,
    IEnumerable<IIntegrationEventHandler<AccountErasedIntegrationEvent>> accountErasedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingSessionMaintainedIntegrationEvent>> trainingSessionMaintainedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingSessionCompletedIntegrationEvent>> trainingSessionCompletedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>> trainingSessionCanceledConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingOccurrenceCanceledIntegrationEvent>> trainingOccurrenceCanceledConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingOccurrenceVenueChangedIntegrationEvent>> trainingOccurrenceVenueChangedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingOccurrencePostponedIntegrationEvent>> trainingOccurrencePostponedConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingOccurrenceRescheduledIntegrationEvent>> trainingOccurrenceRescheduledConsumers,
    IEnumerable<IIntegrationEventHandler<ParticipantEnrolledIntegrationEvent>> participantEnrolledConsumers,
    IEnumerable<IIntegrationEventHandler<EnrollmentRefusedIntegrationEvent>> enrollmentRefusedConsumers,
    IEnumerable<IIntegrationEventHandler<AnswerRemovedIntegrationEvent>> answerRemovedConsumers,
    IEnumerable<IIntegrationEventHandler<SeatOfferedIntegrationEvent>> seatOfferedConsumers,
    IEnumerable<IIntegrationEventHandler<ParticipantDeclinedOccurrenceIntegrationEvent>> participantDeclinedOccurrenceConsumers,
    IEnumerable<IIntegrationEventHandler<ParticipationBreakRequestedIntegrationEvent>> breakRequestedConsumers,
    IEnumerable<IIntegrationEventHandler<ParticipationBreakDecidedIntegrationEvent>> breakDecidedConsumers,
    IEnumerable<IIntegrationEventHandler<ParticipantReturnedFromBreakIntegrationEvent>> returnedFromBreakConsumers,
    IEnumerable<IIntegrationEventHandler<MakeUpChangedIntegrationEvent>> makeUpChangedConsumers,
    IEnumerable<IIntegrationEventHandler<RoomClosureAffectedSessionIntegrationEvent>> roomClosureAffectedSessionConsumers,
    IEnumerable<IIntegrationEventHandler<NewDateReminderDueIntegrationEvent>> newDateReminderDueConsumers,
    IEnumerable<IIntegrationEventHandler<NewDateEscalationDueIntegrationEvent>> newDateEscalationDueConsumers,
    IEnumerable<IIntegrationEventHandler<ParticipantLeftIntegrationEvent>> participantLeftConsumers,
    IEnumerable<IIntegrationEventHandler<ParticipantWithdrewIntegrationEvent>> participantWithdrewConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingSessionRemoteAccessChangedIntegrationEvent>> remoteAccessChangedConsumers,
    IEnumerable<IIntegrationEventHandler<EnrollmentReconfirmationDueIntegrationEvent>> reconfirmationDueConsumers,
    IEnumerable<IIntegrationEventHandler<TrainingOccurrenceReminderDueIntegrationEvent>> occurrenceReminderDueConsumers,
    IEnumerable<IIntegrationEventHandler<FeedbackReminderDueIntegrationEvent>> feedbackReminderDueConsumers,
    IEnumerable<IIntegrationEventHandler<ParticipantChangedSeatIntegrationEvent>> participantChangedSeatConsumers,
    IEnumerable<IIntegrationEventHandler<TrainerReplacementChangedIntegrationEvent>> replacementConsumers)
{
    /// <summary>
    /// Hands the fact to each of its registered consumers, in registration order, skipping the
    /// ones already delivered and isolating each from its neighbors' failures. Answers who
    /// delivered this pass and who failed (ADR 0034).
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="alreadyDelivered">The ledger's answer: consumers this message already reached.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    [SuppressMessage("Style", "IDE0072:Add missing cases to switch expression",
        Justification = "The switch names every case of IntegrationEvent, a closed record, and the compiler holds it to that: an event without an arm is CS8509 until it gets one. IDE0072 in the .NET 11.0.100 SDK does not yet read closed hierarchies and asks for a discard, which would turn that compile-time check back into the runtime exception it replaced. IDE0079 reports this suppression the day the analyzer learns (ADR 0102).")]
    public Task<DispatchOutcome> DispatchAsync(
        IntegrationEvent integrationEvent,
        IReadOnlySet<string> alreadyDelivered,
        CancellationToken cancellationToken) =>
        integrationEvent switch
        {
            TrainerCreatedIntegrationEvent fact => HandleAllAsync(trainerCreatedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainerContactEmailChangedIntegrationEvent fact => HandleAllAsync(contactEmailChangedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainerSuspendedIntegrationEvent fact => HandleAllAsync(trainerSuspendedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainerReinstatedIntegrationEvent fact => HandleAllAsync(trainerReinstatedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainerContactedIntegrationEvent fact => HandleAllAsync(trainerContactedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingCreatedIntegrationEvent fact => HandleAllAsync(trainingCreatedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingEditedIntegrationEvent fact => HandleAllAsync(trainingEditedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingTransferredIntegrationEvent fact => HandleAllAsync(trainingTransferredConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingPublishedIntegrationEvent fact => HandleAllAsync(trainingPublishedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingUnpublishedIntegrationEvent fact => HandleAllAsync(trainingUnpublishedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingWithheldIntegrationEvent fact => HandleAllAsync(trainingWithheldConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingDeletedIntegrationEvent fact => HandleAllAsync(trainingDeletedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainerDeletedIntegrationEvent fact => HandleAllAsync(trainerDeletedConsumers, fact, alreadyDelivered, cancellationToken),
            PasswordResetRequestedIntegrationEvent fact => HandleAllAsync(passwordResetRequestedConsumers, fact, alreadyDelivered, cancellationToken),
            EmailVerificationRequestedIntegrationEvent fact => HandleAllAsync(emailVerificationRequestedConsumers, fact, alreadyDelivered, cancellationToken),
            PasswordChangedIntegrationEvent fact => HandleAllAsync(passwordChangedConsumers, fact, alreadyDelivered, cancellationToken),
            AccountErasedIntegrationEvent fact => HandleAllAsync(accountErasedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingSessionMaintainedIntegrationEvent fact => HandleAllAsync(trainingSessionMaintainedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingSessionCompletedIntegrationEvent fact => HandleAllAsync(trainingSessionCompletedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingSessionCanceledIntegrationEvent fact => HandleAllAsync(trainingSessionCanceledConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingOccurrenceVenueChangedIntegrationEvent fact => HandleAllAsync(trainingOccurrenceVenueChangedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingOccurrenceCanceledIntegrationEvent fact => HandleAllAsync(trainingOccurrenceCanceledConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingOccurrencePostponedIntegrationEvent fact => HandleAllAsync(trainingOccurrencePostponedConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingOccurrenceRescheduledIntegrationEvent fact => HandleAllAsync(trainingOccurrenceRescheduledConsumers, fact, alreadyDelivered, cancellationToken),
            ParticipantEnrolledIntegrationEvent fact => HandleAllAsync(participantEnrolledConsumers, fact, alreadyDelivered, cancellationToken),
            TrainerReplacementChangedIntegrationEvent fact => HandleAllAsync(replacementConsumers, fact, alreadyDelivered, cancellationToken),
            EnrollmentRefusedIntegrationEvent fact => HandleAllAsync(enrollmentRefusedConsumers, fact, alreadyDelivered, cancellationToken),
            AnswerRemovedIntegrationEvent fact => HandleAllAsync(answerRemovedConsumers, fact, alreadyDelivered, cancellationToken),
            SeatOfferedIntegrationEvent fact => HandleAllAsync(seatOfferedConsumers, fact, alreadyDelivered, cancellationToken),
            ParticipantDeclinedOccurrenceIntegrationEvent fact => HandleAllAsync(participantDeclinedOccurrenceConsumers, fact, alreadyDelivered, cancellationToken),
            ParticipationBreakRequestedIntegrationEvent fact => HandleAllAsync(breakRequestedConsumers, fact, alreadyDelivered, cancellationToken),
            ParticipationBreakDecidedIntegrationEvent fact => HandleAllAsync(breakDecidedConsumers, fact, alreadyDelivered, cancellationToken),
            ParticipantReturnedFromBreakIntegrationEvent fact => HandleAllAsync(returnedFromBreakConsumers, fact, alreadyDelivered, cancellationToken),
            MakeUpChangedIntegrationEvent fact => HandleAllAsync(makeUpChangedConsumers, fact, alreadyDelivered, cancellationToken),
            RoomClosureAffectedSessionIntegrationEvent fact => HandleAllAsync(roomClosureAffectedSessionConsumers, fact, alreadyDelivered, cancellationToken),
            NewDateReminderDueIntegrationEvent fact => HandleAllAsync(newDateReminderDueConsumers, fact, alreadyDelivered, cancellationToken),
            NewDateEscalationDueIntegrationEvent fact => HandleAllAsync(newDateEscalationDueConsumers, fact, alreadyDelivered, cancellationToken),
            ParticipantLeftIntegrationEvent fact => HandleAllAsync(participantLeftConsumers, fact, alreadyDelivered, cancellationToken),
            ParticipantWithdrewIntegrationEvent fact => HandleAllAsync(participantWithdrewConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingSessionRemoteAccessChangedIntegrationEvent fact => HandleAllAsync(remoteAccessChangedConsumers, fact, alreadyDelivered, cancellationToken),
            EnrollmentReconfirmationDueIntegrationEvent fact => HandleAllAsync(reconfirmationDueConsumers, fact, alreadyDelivered, cancellationToken),
            TrainingOccurrenceReminderDueIntegrationEvent fact => HandleAllAsync(occurrenceReminderDueConsumers, fact, alreadyDelivered, cancellationToken),
            FeedbackReminderDueIntegrationEvent fact => HandleAllAsync(feedbackReminderDueConsumers, fact, alreadyDelivered, cancellationToken),
            ParticipantChangedSeatIntegrationEvent fact => HandleAllAsync(participantChangedSeatConsumers, fact, alreadyDelivered, cancellationToken),
        };

    private static async Task<DispatchOutcome> HandleAllAsync<TEvent>(
        IEnumerable<IIntegrationEventHandler<TEvent>> consumers,
        TEvent integrationEvent,
        IReadOnlySet<string> alreadyDelivered,
        CancellationToken cancellationToken)
        where TEvent : IntegrationEvent
    {
        var delivered = new List<string>();
        var failures = new List<ConsumerFailure>();

        foreach (var consumer in consumers)
        {
            if (alreadyDelivered.Contains(consumer.ConsumerName))
            {
                continue;
            }

            // One span per consumer, named by the ledger identity the outcome is settled under:
            // the trace then shows exactly what the retry story is made of — which consumers
            // settled, which one failed, and what the next attempt still owes (ADR 0097).
            using var activity = OutboxTelemetry.Source.StartActivity(consumer.ConsumerName);

            try
            {
                await consumer.HandleAsync(integrationEvent, cancellationToken);
                delivered.Add(consumer.ConsumerName);
                activity?.SetTag(OutboxTelemetry.OutcomeTag, OutboxTelemetry.DeliveredOutcome);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // The isolation itself: a consumer's failure is its own outcome, and its
                // neighbors still get the fact. A shutdown is not an outcome: it propagates whole, and
                // the pass it aborts re-runs, which is the at-least-once window the lease already
                // implies. The token says whether this is one, because a dependency that ran out
                // of time throws the same exception, and that is a failure like any other.
                activity?.SetTag(OutboxTelemetry.OutcomeTag, OutboxTelemetry.FailedOutcome);
                activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
                activity?.AddException(exception);
                failures.Add(new ConsumerFailure(consumer.ConsumerName, exception));
            }
        }

        return new DispatchOutcome(delivered, failures);
    }
}
