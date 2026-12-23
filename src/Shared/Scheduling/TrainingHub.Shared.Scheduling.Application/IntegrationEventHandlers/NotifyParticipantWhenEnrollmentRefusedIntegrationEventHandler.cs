using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>Notifies only the refused participant, in the language of their current account.</summary>
public sealed class NotifyParticipantWhenEnrollmentRefusedIntegrationEventHandler(
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<EnrollmentRefusedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "NotifyParticipantOfRefusal";

    /// <inheritdoc />
    public async Task HandleAsync(EnrollmentRefusedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var member = await participantQuery.GetByEnrollmentIdAsync(
            integrationEvent.EnrollmentId, integrationEvent.ParticipantId, cancellationToken);
        if (member is null)
        {
            return;
        }

        var title = await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);
        var notice = composer.EnrollmentRefused(
            member.Language, member.Addressee, title, integrationEvent.TrainerId, member.SeatHasAPrice);
        await emailSender.SendAsync(new EmailMessage(member.EmailAddress, notice.Subject, notice.Body), cancellationToken);
    }
}
