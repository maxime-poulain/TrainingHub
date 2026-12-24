using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;

namespace TrainingHub.Shared.Scheduling.Application.EventHandlers;

/// <summary>Checks each candidate before commit. Skipping one raises the next candidate's event.</summary>
/// <remarks>
/// A seat held before the opening is published as it is: its member was checked just before the offer, because
/// somebody who cannot enroll there keeps their priority instead of losing it (ADR 0213).
/// </remarks>
public sealed class PublishIntegrationEventWhenSeatOfferedDomainEventHandler(
    ITrainingSessionRepository sessions,
    ITrainerIdentityQuery trainers,
    IParticipantVerification verification,
    IEnrollmentRepository enrollments,
    IIntegrationEventPublisher<ISchedulingUnitOfWork> publisher)
    : IDomainEventHandler<SeatOfferedDomainEvent>
{
    /// <inheritdoc />
    public async ValueTask Handle(SeatOfferedDomainEvent notification, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notification);

        var session = await sessions.GetPublishedAsync(notification.TrainingSessionId, cancellationToken);
        if (session is null || !session.WaitingEntries.Any(entry => entry.Id == notification.WaitingEntryId))
        {
            return;
        }

        var member = notification.Member;
        if (session.EnrollmentPeriod?.HasOpenedAt(notification.AcceptancePeriod.OpensAt) == false)
        {
            await PublishAsync(notification, cancellationToken);
            return;
        }

        var trainer = await trainers.GetByUserIdAsync(member.Value, cancellationToken);
        var eligibilityResult = await EnrollmentDomainService.CheckEligibilityAsync(
            session, member, trainer is null ? null : TrainerId.Create(trainer.TrainerId),
            verification, enrollments, cancellationToken);
        if (!eligibilityResult.Match(() => true, _ => false))
        {
            // They declined nothing, so what they asked in other sessions stays (WAI-16).
            session.ReleaseWaitingEntry(member, notification.AcceptancePeriod.OpensAt).Switch(
                () => sessions.Update(session),
                _ => throw new InvalidOperationException("The session kept a candidate who may not enroll."));
            return;
        }

        await PublishAsync(notification, cancellationToken);
    }

    private async Task PublishAsync(SeatOfferedDomainEvent offer, CancellationToken cancellationToken)
        => await publisher.PublishAsync(new SeatOfferedIntegrationEvent(
            offer.TrainingSessionId.Value, offer.WaitingEntryId.Value, offer.Member.Value), cancellationToken);
}
