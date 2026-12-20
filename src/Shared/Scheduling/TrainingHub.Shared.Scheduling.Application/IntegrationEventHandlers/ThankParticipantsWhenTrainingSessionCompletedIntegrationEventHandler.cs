using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>Thanks the people enrolled without inferring who attended or earned a certificate.</summary>
public sealed class ThankParticipantsWhenTrainingSessionCompletedIntegrationEventHandler(
    IParticipantAccountQuery participants,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<TrainingSessionCompletedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "ThankParticipantsAtCompletion";

    /// <inheritdoc />
    public async Task HandleAsync(TrainingSessionCompletedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var accounts = await participants.GetByTrainingSessionIdAsync(integrationEvent.TrainingSessionId, cancellationToken);
        foreach (var account in accounts.Where(account => account.CanceledEnrollmentId is null))
        {
            var notice = composer.SessionCompleted(account.Language, account.Addressee);
            await emailSender.SendAsync(new EmailMessage(account.EmailAddress, notice.Subject, notice.Body), cancellationToken);
        }
    }
}
