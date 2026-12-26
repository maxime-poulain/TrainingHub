using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Reminds a participant that the survey of their session closes within a day (ADR 0221).
/// </summary>
/// <remarks>
/// The invitation is read again first. A delivery retried after the participant answered, after their mark was
/// corrected to absent, after they erased their account, after their right to answer was suspended or after the survey closed
/// writes nothing.
/// </remarks>
public sealed class RemindParticipantWhenFeedbackReminderDueIntegrationEventHandler(
    IFeedbackInvitationQuery invitations,
    IParticipantAccountQuery participants,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    TimeProvider timeProvider)
    : IIntegrationEventHandler<FeedbackReminderDueIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "RemindParticipantOfFeedback";

    /// <inheritdoc />
    public async Task HandleAsync(FeedbackReminderDueIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var enrollmentId = integrationEvent.EnrollmentId;
        var invited = await invitations.GetByEnrollmentIdsAsync([enrollmentId], timeProvider.GetUtcNow(), cancellationToken);
        if (invited.GetValueOrDefault(enrollmentId) is not { AsksForAnswer: true } invitation
            || await participants.GetByParticipantIdAsync(invitation.ParticipantId, cancellationToken) is not { } participant)
        {
            return;
        }

        var notice = composer.FeedbackReminder(
            participant.Language,
            participant.Addressee,
            await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken),
            new FeedbackNotice(enrollmentId, invitation.ClosesAt));
        await emailSender.SendAsync(new EmailMessage(participant.EmailAddress, notice.Subject, notice.Body), cancellationToken);
    }
}
