using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Confirms to a member that they hold a seat in a session.
/// </summary>
/// <remarks>
/// Written to the address the member signs in with, in their language, read where the address is
/// read (ADR 0091, ADR 0136), with how to get in from the seat, read when it is sent (ADR 0138).
/// An account gone by the time the fact is delivered has nobody left to confirm anything to.
/// </remarks>
public sealed class NotifyParticipantWhenParticipantEnrolledIntegrationEventHandler(
    IParticipantAccountQuery participantQuery,
    IEnrollmentAccessQuery accessQuery,
    ITrainingTitleQuery titleQuery,
    INotificationComposer composer,
    IEmailSender emailSender)
    : IIntegrationEventHandler<ParticipantEnrolledIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "ConfirmEnrollmentToParticipant";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(ParticipantEnrolledIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        if (await SeatNoticeReading.ForTheMemberAsync(
                integrationEvent, participantQuery, titleQuery, cancellationToken) is not { } read)
        {
            return;
        }

        var member = read.Member;
        var access = await accessQuery.GetByEnrollmentIdAsync(integrationEvent.EnrollmentId, cancellationToken);
        var moved = await accessQuery.GetMovedClassesAsync(integrationEvent.EnrollmentId, cancellationToken);
        var notification = composer.EnrollmentConfirmed(member.Language, member.Addressee, read.Seat, access?.ToNotice(),
            [.. moved.Select(item => item.Notice)]);

        await emailSender.SendAsync(
            new EmailMessage(member.EmailAddress, notification.Subject, notification.Body),
            cancellationToken);
    }
}
