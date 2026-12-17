using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Confirms to a member that the seat they gave back is given back.
/// </summary>
/// <remarks>
/// Written to the address the member signs in with, in their language, read where the address is
/// read (ADR 0091, ADR 0136). An account gone by the time the fact is delivered has nobody left to
/// confirm anything to.
/// </remarks>
public sealed class NotifyParticipantWhenParticipantWithdrewIntegrationEventHandler(
    IParticipantAccountQuery participantQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<ParticipantWithdrewIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "ConfirmWithdrawalToParticipant";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(ParticipantWithdrewIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (await SeatNoticeReading.ForTheMemberAsync(
                integrationEvent, participantQuery, titleQuery, cancellationToken) is not { } read)
        {
            return;
        }

        var member = read.Member;
        var notification = composer.WithdrawalConfirmed(member.Language, member.Addressee, read.Seat);

        await emailSender.SendAsync(
            new EmailMessage(member.EmailAddress, notification.Subject, notification.Body),
            cancellationToken);
    }
}
