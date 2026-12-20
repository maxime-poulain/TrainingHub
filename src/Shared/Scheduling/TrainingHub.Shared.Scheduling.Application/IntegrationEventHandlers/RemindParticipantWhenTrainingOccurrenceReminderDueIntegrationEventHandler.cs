using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Reminds a participant of an occurrence that starts within a day: when, where or how to join
/// from the seat they hold for that occurrence, and who gives it (ADR 0140, ADR 0142).
/// </summary>
/// <remarks>
/// <para>
/// Everything the reminder says is read when it is written. The fact only says a reminder was due,
/// and for which start: an enrollment no longer confirmed, a session no longer published, an
/// occurrence gone, moved since, or already started, is reminded of nothing. A moved occurrence is
/// due a reminder of its own for its new start.
/// </para>
/// <para>
/// The participant is written to in their own language, at the address read beside it (ADR 0091),
/// and reads the way in of the seat they hold for that occurrence alone (ADR 0138, ADR 0142).
/// </para>
/// </remarks>
public sealed class RemindParticipantWhenTrainingOccurrenceReminderDueIntegrationEventHandler(
    IOccurrenceReminderQuery reminderQuery,
    IParticipantAccountQuery participantQuery,
    ITrainerAccountQuery trainerQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender,
    TimeProvider timeProvider)
    : IIntegrationEventHandler<TrainingOccurrenceReminderDueIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "RemindParticipantOfOccurrence";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(TrainingOccurrenceReminderDueIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var occurrence = await reminderQuery.GetByEnrollmentIdAsync(
            integrationEvent.EnrollmentId,
            integrationEvent.TrainingOccurrenceId,
            cancellationToken);

        if (occurrence is null
            || occurrence.StartsAt != integrationEvent.StartsAt
            || occurrence.StartsAt <= timeProvider.GetUtcNow())
        {
            return;
        }

        var participant = await participantQuery.GetByParticipantIdAsync(integrationEvent.ParticipantId, cancellationToken);

        if (participant is null)
        {
            return;
        }

        var title = await titleQuery.TitleOfAsync(integrationEvent.TrainingId, cancellationToken);
        var trainer = await trainerQuery.GetByTrainerIdAsync(integrationEvent.TrainerId, cancellationToken);

        var notification = composer.OccurrenceReminder(
            participant.Language,
            participant.Addressee,
            new OccurrenceReminderNotice(
                title,
                new NoticeSchedule(occurrence.StartsAt, occurrence.EndsAt),
                occurrence.Seat,
                occurrence.OccurrenceNumber,
                occurrence.OccurrenceCount,
                trainer is null ? null : $"{trainer.Firstname} {trainer.Lastname}"),
            occurrence.Access?.ToNotice());

        await emailSender.SendAsync(
            new EmailMessage(participant.EmailAddress, notification.Subject, notification.Body),
            cancellationToken);
    }
}
