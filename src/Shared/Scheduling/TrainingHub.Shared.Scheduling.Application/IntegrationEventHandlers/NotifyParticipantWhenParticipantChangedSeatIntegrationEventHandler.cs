using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Confirms to a participant the seat they now hold for one occurrence, and until when they may
/// change it again (ADR 0143).
/// </summary>
/// <remarks>
/// Written to the address the member signs in with, in their language, read where the address is
/// read (ADR 0091). It says nothing of the way in: the reminder sent a day before the occurrence
/// gives it from the seat held then (ADR 0140), and a seat can no longer change by that time. An
/// account gone by the time the fact is delivered has nobody left to confirm anything to.
/// </remarks>
public sealed class NotifyParticipantWhenParticipantChangedSeatIntegrationEventHandler(
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<ParticipantChangedSeatIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "ConfirmSeatChangeToParticipant";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(ParticipantChangedSeatIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (await participantQuery.GetByParticipantIdAsync(integrationEvent.ParticipantId, cancellationToken) is not { } member)
        {
            return;
        }

        var notification = composer.SeatChangeConfirmed(
            member.Language,
            member.Addressee,
            await SeatNoticeReading.ChangeOfAsync(integrationEvent, titleQuery, cancellationToken),
            integrationEvent.StartsAt - TrainingSession.SeatChangeNotice);

        await emailSender.SendAsync(
            new EmailMessage(member.EmailAddress, notification.Subject, notification.Body),
            cancellationToken);
    }
}
