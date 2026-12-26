using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Thanks the people enrolled, and asks those who attended a class for their opinion in the same email.
/// </summary>
/// <remarks>
/// The thanks say nothing of attendance or certificates (ADR 0180). The invitation travels with them so that
/// nobody receives a second notice, and only while the survey still accepts answers (ADR 0220). A participant whose right to
/// answer is suspended is thanked alone (ADR 0225).
/// </remarks>
public sealed class ThankParticipantsWhenTrainingSessionCompletedIntegrationEventHandler(
    IParticipantAccountQuery participants,
    IFeedbackInvitationQuery invitations,
    INotificationComposer composer,
    IEmailSender emailSender,
    TimeProvider timeProvider)
    : IIntegrationEventHandler<TrainingSessionCompletedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "ThankParticipantsAtCompletion";

    /// <inheritdoc />
    public async Task HandleAsync(TrainingSessionCompletedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var accounts = await participants.GetByTrainingSessionIdAsync(integrationEvent.TrainingSessionId, cancellationToken);
        var invited = await invitations.GetByTrainingSessionIdAsync(
            integrationEvent.TrainingSessionId, timeProvider.GetUtcNow(), cancellationToken);
        foreach (var account in accounts.Where(account => account.CanceledEnrollmentId is null))
        {
            var request = invited.GetValueOrDefault(account.AccountId) is { AsksForAnswer: true } invitation
                ? new FeedbackNotice(invitation.EnrollmentId, invitation.ClosesAt)
                : null;
            var notice = composer.SessionCompleted(account.Language, account.Addressee, request);
            await emailSender.SendAsync(new EmailMessage(account.EmailAddress, notice.Subject, notice.Body), cancellationToken);
        }
    }
}
