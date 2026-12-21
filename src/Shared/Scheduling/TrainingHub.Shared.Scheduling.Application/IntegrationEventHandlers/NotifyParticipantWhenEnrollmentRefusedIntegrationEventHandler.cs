using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>Notifies only the refused participant, in the language of their current account.</summary>
/// <remarks>
/// The fact carries identifiers alone (ADR 0147). The amount owed is read when the notice is
/// written, from the same refund port the enrollment reads and the cancellation notice ask.
/// </remarks>
public sealed class NotifyParticipantWhenEnrollmentRefusedIntegrationEventHandler(
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    IEnrollmentRefundQuery refunds,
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

        var member = await participantQuery.GetByParticipantIdAsync(integrationEvent.ParticipantId, cancellationToken);
        if (member is null)
        {
            return;
        }

        var title = await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);
        var refund = await refunds.GetRefusalRefundDueAsync(integrationEvent.EnrollmentId, cancellationToken);
        var notice = composer.EnrollmentRefused(member.Language, member.Addressee, title, integrationEvent.TrainerId, refund);
        await emailSender.SendAsync(new EmailMessage(member.EmailAddress, notice.Subject, notice.Body), cancellationToken);
    }
}
