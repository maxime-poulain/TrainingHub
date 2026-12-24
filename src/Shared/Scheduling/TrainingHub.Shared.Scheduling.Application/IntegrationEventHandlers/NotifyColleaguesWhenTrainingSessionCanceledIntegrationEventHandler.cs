using Microsoft.Extensions.Logging;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells each colleague who was still to teach a class of a canceled session that they are free (NOT-55).
/// </summary>
/// <remarks>
/// Whoever canceled it, because the colleague did not. One email lists all their classes. It says nothing about the
/// trainer or the cause. If a send fails, the whole fact is delivered again, and a colleague already told may be told
/// twice (NOT-07).
/// </remarks>
public sealed class NotifyColleaguesWhenTrainingSessionCanceledIntegrationEventHandler(
    IFreedColleagueQuery colleagues,
    ITrainerAccountQuery trainers,
    ITrainingTitleQuery titles,
    INotificationComposer composer,
    IEmailSender emailSender,
    ILogger<NotifyColleaguesWhenTrainingSessionCanceledIntegrationEventHandler> logger)
    : IIntegrationEventHandler<TrainingSessionCanceledIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyColleaguesOfCancellation";

    /// <inheritdoc />
    public async Task HandleAsync(TrainingSessionCanceledIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var freed = await colleagues.GetByTrainingSessionIdAsync(integrationEvent.TrainingSessionId, cancellationToken);
        if (freed.Count == 0)
        {
            return;
        }

        var title = await titles.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);
        foreach (var colleague in freed)
        {
            if (await trainers.GetByTrainerIdAsync(colleague.TrainerId, cancellationToken) is not { } account)
            {
                logger.LogWarning(
                    "Session {TrainingSessionId} was canceled but colleague {TrainerId} has no account to notify.",
                    integrationEvent.TrainingSessionId, colleague.TrainerId);
                continue;
            }

            var notice = composer.HeldClassesCanceled(
                account.Language, $"{account.Firstname} {account.Lastname}", title, colleague.Starts, colleague.WasAskedBack);
            await emailSender.SendAsync(new EmailMessage(account.EmailAddress, notice.Subject, notice.Body), cancellationToken);
        }
    }
}
