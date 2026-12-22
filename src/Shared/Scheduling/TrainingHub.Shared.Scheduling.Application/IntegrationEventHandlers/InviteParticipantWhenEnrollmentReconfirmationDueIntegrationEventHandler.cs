using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>Invites the current participant only while a reply is still due.</summary>
public sealed class InviteParticipantWhenEnrollmentReconfirmationDueIntegrationEventHandler(
    IReconfirmationQuery invitations,
    IParticipantAccountQuery accounts,
    INotificationComposer composer,
    IEmailSender emailSender,
    TimeProvider timeProvider) : IIntegrationEventHandler<EnrollmentReconfirmationDueIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "InviteParticipantToReconfirm";

    /// <inheritdoc />
    public async Task HandleAsync(EnrollmentReconfirmationDueIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var invitation = await invitations.FindAsync(integrationEvent.EnrollmentId, integrationEvent.FirstScheduleId,
            timeProvider.GetUtcNow(), cancellationToken);
        if (invitation is null)
        {
            return;
        }

        var participant = await accounts.GetByParticipantIdAsync(invitation.ParticipantId, cancellationToken);
        if (participant is null)
        {
            return;
        }

        var notification = composer.ReconfirmationInvitation(
            participant.Language, participant.Addressee, invitation.Title, invitation.StartsAt);
        await emailSender.SendAsync(
            new EmailMessage(participant.EmailAddress, notification.Subject, notification.Body), cancellationToken);
    }
}
