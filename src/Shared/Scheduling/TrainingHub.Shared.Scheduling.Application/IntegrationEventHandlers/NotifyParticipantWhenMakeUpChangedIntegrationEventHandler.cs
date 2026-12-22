using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells a participant what became of the class they asked to make up (ADR 0200). Their own request and
/// their own cancellation need no notice.
/// </summary>
public sealed class NotifyParticipantWhenMakeUpChangedIntegrationEventHandler(
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<MakeUpChangedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyParticipantOfMakeUp";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(MakeUpChangedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        // An account gone since has nobody left to tell anything to.
        if (integrationEvent.Step is not ("Proposed" or "Refused" or "Booked" or "Moved" or "Reopened")
            || await participantQuery.GetByParticipantIdAsync(integrationEvent.ParticipantId, cancellationToken) is not { } member)
        {
            return;
        }

        var notification = composer.MakeUpChanged(
            member.Language,
            member.Addressee,
            await integrationEvent.ToNoticeAsync(titleQuery, cancellationToken),
            integrationEvent.EnrollmentId);

        await emailSender.SendAsync(
            new EmailMessage(member.EmailAddress, notification.Subject, notification.Body),
            cancellationToken);
    }
}
