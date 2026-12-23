using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>Confirms to a participant the class they declined, those they keep and what is due (ADR 0196).</summary>
public sealed class NotifyParticipantWhenParticipantDeclinedOccurrenceIntegrationEventHandler(
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<ParticipantDeclinedOccurrenceIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "ConfirmDeclinedOccurrenceToParticipant";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(ParticipantDeclinedOccurrenceIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        // An account gone since has nobody left to confirm anything to.
        if (await participantQuery.GetByEnrollmentIdAsync(
                integrationEvent.EnrollmentId, integrationEvent.ParticipantId, cancellationToken) is not { } member)
        {
            return;
        }

        var notification = composer.OccurrenceDeclineConfirmed(
            member.Language,
            member.Addressee,
            await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken),
            new NoticeSchedule(integrationEvent.StartsAt, integrationEvent.EndsAt),
            member.SeatHasAPrice);

        await emailSender.SendAsync(
            new EmailMessage(member.EmailAddress, notification.Subject, notification.Body),
            cancellationToken);
    }
}
