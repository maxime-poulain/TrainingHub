using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>Warn the session trainer separately from the ordinary enrollment notice (ENR-39).</summary>
public sealed class AlertTrainerWhenParticipantEnrolledIntegrationEventHandler(
    INegativeRecordQuery records,
    ITrainerAccountQuery trainers,
    IParticipantAccountQuery participants,
    INotificationComposer composer,
    IEmailSender emailSender,
    TimeProvider timeProvider)
    : IIntegrationEventHandler<ParticipantEnrolledIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "WarnTrainerOfNegativeRecord";

    /// <inheritdoc />
    public async Task HandleAsync(ParticipantEnrolledIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var count = await records.CountAsync(integrationEvent.EnrollmentId, integrationEvent.ParticipantId,
            timeProvider.GetUtcNow(), cancellationToken);
        if (count == 0)
        {
            return;
        }

        // Resolve both accounts at delivery. An address never substitutes for the participant's name.
        var trainer = await trainers.GetByTrainerIdAsync(integrationEvent.TrainerId, cancellationToken);
        if (trainer is null || await participants.GetByParticipantIdAsync(integrationEvent.ParticipantId, cancellationToken)
                is not { Firstname: { } firstname, Lastname: { } lastname })
        {
            return;
        }

        var notification = composer.NegativeRecordAlert(
            trainer.Language, $"{trainer.Firstname} {trainer.Lastname}", $"{firstname} {lastname}",
            count, integrationEvent.ParticipantId);
        await emailSender.SendAsync(
            new EmailMessage(trainer.EmailAddress, notification.Subject, notification.Body),
            cancellationToken);
    }
}
