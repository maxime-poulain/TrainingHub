using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>Reassures confirmed participants that the catalog change leaves their session in place.</summary>
public sealed class NotifyParticipantsWhenTrainingSessionMaintainedIntegrationEventHandler(
    IParticipantAccountQuery participants,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    TimeProvider clock)
    : IIntegrationEventHandler<TrainingSessionMaintainedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyParticipantsOfMaintainedSession";

    /// <inheritdoc />
    public async Task HandleAsync(TrainingSessionMaintainedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var session = await participants.GetMaintainedSessionAsync(
            integrationEvent.TrainingSessionId, clock.GetUtcNow(), cancellationToken);
        if (session is null)
        {
            return;
        }

        var title = await titleQuery.TitleOfAsync(session.TrainingId, cancellationToken);
        foreach (var account in session.Participants)
        {
            var notice = composer.SessionMaintained(account.Language, account.Addressee, title, session.StartsAt);
            await emailSender.SendAsync(new EmailMessage(account.EmailAddress, notice.Subject, notice.Body), cancellationToken);
        }
    }
}
