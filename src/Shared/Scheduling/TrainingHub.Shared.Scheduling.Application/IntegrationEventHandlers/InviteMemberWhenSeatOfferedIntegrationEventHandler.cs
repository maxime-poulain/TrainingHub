using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>Deliver only an invitation still held by this account, even on a delayed retry.</summary>
public sealed class InviteMemberWhenSeatOfferedIntegrationEventHandler(
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    IWaitingEntryQuery entries,
    TimeProvider timeProvider,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<SeatOfferedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "InviteMemberToEnrollOnsite";

    /// <inheritdoc />
    public async Task HandleAsync(SeatOfferedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var member = await participantQuery.GetByParticipantIdAsync(integrationEvent.MemberId, cancellationToken);
        if (member is null)
        {
            return;
        }

        var entry = await entries.GetAsync(
            integrationEvent.TrainingSessionId, integrationEvent.MemberId, timeProvider.GetUtcNow(), cancellationToken);
        if (entry?.ExpiresAt is not { } deadline || entry.Id != integrationEvent.WaitingEntryId)
        {
            return;
        }

        var title = await titleQuery.TitleOfAsync(entry.TrainingId, cancellationToken);
        if (timeProvider.GetUtcNow() >= deadline)
        {
            return;
        }

        // The first occurrence that still has a date: a former slot is offered to nobody as the day
        // the session begins (ADR 0186).
        var offer = new SeatOfferDetails(
            integrationEvent.TrainingSessionId,
            entry.Id,
            entry.Occurrences.FirstOrDefault(occurrence => !occurrence.Postponed)?.StartsAt,
            entry.AmountIncludingVat,
            deadline)
        { Remote = entry.Remote, LateInvitation = entry.LateInvitation, OpensToEverybodyAt = entry.OpensToEverybodyAt };
        var notice = composer.SeatOffered(member.Language, member.Addressee, title, offer);
        await emailSender.SendAsync(new EmailMessage(member.EmailAddress, notice.Subject, notice.Body), cancellationToken);
    }
}
