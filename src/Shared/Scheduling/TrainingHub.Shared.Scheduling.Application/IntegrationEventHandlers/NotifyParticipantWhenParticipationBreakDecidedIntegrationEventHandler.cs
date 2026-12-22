using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>Tells a participant what the trainer answered to their request for a break (ADR 0199).</summary>
public sealed class NotifyParticipantWhenParticipationBreakDecidedIntegrationEventHandler(
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<ParticipationBreakDecidedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyParticipantOfBreakDecision";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(ParticipationBreakDecidedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        // An account gone since has nobody left to tell anything to.
        if (await participantQuery.GetByParticipantIdAsync(integrationEvent.ParticipantId, cancellationToken) is not { } member)
        {
            return;
        }

        var notification = composer.BreakDecided(
            member.Language,
            member.Addressee,
            new BreakNotice(
                await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken),
                integrationEvent.MissedClasses,
                integrationEvent.FirstMissedStart,
                integrationEvent.ReturnStart),
            integrationEvent.Approved);

        await emailSender.SendAsync(
            new EmailMessage(member.EmailAddress, notification.Subject, notification.Body),
            cancellationToken);
    }
}
