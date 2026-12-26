using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackRightAggregate;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Tells whoever wrote an answer the administration removed, and nobody else, what the removal costs them: the warnings
/// active at the decision, when this one ends, and until when the third one suspends their right to answer (ADR 0225).
/// </summary>
/// <remarks>An account erased since the removal is not written to: the warning went with it.</remarks>
public sealed class WarnAuthorWhenAnswerRemovedIntegrationEventHandler(
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<AnswerRemovedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "WarnAuthorOfRemovedAnswer";

    /// <inheritdoc />
    public async Task HandleAsync(AnswerRemovedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (await participantQuery.GetByRemovedAnswerIdAsync(integrationEvent.RemovedAnswerId, cancellationToken) is not { } warned)
        {
            return;
        }

        var author = warned.Account;
        var title = warned.TrainingId is { } training ? await titleQuery.TitleOfAsync(training, cancellationToken) : null;
        var notice = composer.CommentRemoved(author.Language, author.Addressee,
            new CommentWarningNotice(title, warned.AboutTheTrainer, warned.Cost.ActiveWarnings, FeedbackRight.MostWarnings,
                warned.Cost.WarningEndsAt, warned.Cost.SuspendedUntil));
        await emailSender.SendAsync(
            new EmailMessage(author.EmailAddress, notice.Subject, notice.Body), cancellationToken);
    }
}
