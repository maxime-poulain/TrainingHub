using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells each participant of a canceled session that it will not take place, and why.
/// </summary>
/// <remarks>
/// Every cancellation reaches it, whoever decided it: the trainer, the settlement of a session
/// below its minimum, or a training or a trainer leaving the catalog (ADR 0132). The notice names
/// the cause and never the note: participants are told the category and nothing else.
/// <para>
/// Who to tell is read when the notice is sent, not carried by the fact, as the account behind a
/// sanctioned trainer is (ADR 0056); so is the training's title, which a deleted training no longer
/// has, and the notice then says "a session" rather than fail. Whether the training is on offer is
/// asked then too: its public page answers only while it is, and neither the title nor the cause tells
/// (NOT-18). Each participant reads the notice in their own language, read beside their address
/// (ADR 0091). Delivery is at least once: a send that fails
/// halfway retries the whole list, and the participants already written to may be written to again.
/// </para>
/// </remarks>
public sealed class NotifyParticipantsWhenTrainingSessionCanceledIntegrationEventHandler(
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    ITrainingOfferQuery offerQuery,
    ISessionCancellationDeliveryQuery deliveryQuery,
    IEnrollmentRefundQuery refunds,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyParticipantsOfCancellation";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(TrainingSessionCanceledIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var participants = await participantQuery.GetByTrainingSessionIdAsync(
            integrationEvent.TrainingSessionId,
            cancellationToken);

        if (participants.Count == 0)
        {
            return;
        }

        var title = await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);

        Guid? offeredTrainingId = await offerQuery.IsOnOfferAsync(integrationEvent.TrainingId, cancellationToken)
            ? integrationEvent.TrainingId
            : null;

        var delivery = await deliveryQuery.GetByTrainingSessionIdAsync(integrationEvent.TrainingSessionId, cancellationToken);

        var amounts = await refunds.GetByEnrollmentIdsAsync(
            [.. participants.Select(participant => participant.CanceledEnrollmentId).OfType<Guid>()], cancellationToken);

        foreach (var participant in participants)
        {
            var refund = participant.CanceledEnrollmentId is { } id ? amounts.GetValueOrDefault(id) : null;
            var notification = composer.SessionCanceled(
                participant.Language,
                participant.Firstname,
                title,
                offeredTrainingId,
                integrationEvent.StartsAt,
                integrationEvent.Cause,
                delivery,
                refund?.FullRefundDue,
                refund?.PartialRefundDue);

            await emailSender.SendAsync(
                new EmailMessage(participant.EmailAddress, notification.Subject, notification.Body),
                cancellationToken);
        }
    }
}
