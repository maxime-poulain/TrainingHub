using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;

/// <summary>
/// Gives back the seats an erased account held in sessions that have not begun.
/// </summary>
/// <remarks>
/// <para>
/// An erased member will not attend, and a seat held for nobody would keep somebody else out. Every
/// enrollment of theirs that still holds a seat in a session not yet begun is withdrawn, through
/// <see cref="EnrollmentDomainService"/> like any withdrawal, so the session counts the seat as
/// free again. An enrollment in a session already under way, or one the session no longer offers,
/// is left as it is: it is history, and it names an account nobody can read a name from any more
/// (ADR 0127). The practical needs it held are not history, and are deleted from both (ADR 0202).
/// </para>
/// <para>
/// A reaction of Scheduling's own aggregates, committed in Scheduling's unit of work once the
/// erasure has committed, like the reactions to the catalog's facts (ADR 0118). A session changed
/// meanwhile raises the conflict, and the outbox delivers the fact again. The refund of each seat is
/// judged at the instant of the erasure all the same: a late delivery costs nobody money (ADR 0227).
/// </para>
/// </remarks>
public sealed class WithdrawEnrollmentsWhenAccountErasedIntegrationEventHandler(
    IEnrollmentRepository enrollmentRepository,
    ITrainingSessionRepository sessionRepository,
    IMakeUpRepository makeUpRepository,
    ISchedulingUnitOfWork unitOfWork,
    TimeProvider timeProvider)
    : IIntegrationEventHandler<AccountErasedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "WithdrawEnrollmentsOfErasedAccount";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(AccountErasedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        var now = timeProvider.GetUtcNow();
        var member = UserId.Create(integrationEvent.UserId);
        var waiting = await sessionRepository.GetWaitingByMemberAsync(member, cancellationToken);
        foreach (var session in waiting)
        {
            session.ReleaseWaitingEntry(member, now).Switch(
                () => sessionRepository.Update(session),
                _ => throw new InvalidOperationException("The waiting entry outlived the erased account."));
        }

        var enrollments = await enrollmentRepository.GetConfirmedByParticipantAsync(
            UserId.Create(integrationEvent.UserId), cancellationToken);

        foreach (var enrollment in enrollments)
        {
            // Practical needs go with the account from every enrollment, whatever its session has
            // become. Always rewritten, so a request saved meanwhile loses on the version (ADR 0202).
            enrollment.DeleteAccommodationRequest().Switch(
                () => enrollmentRepository.Update(enrollment),
                _ => throw new InvalidOperationException("The accommodation request outlived the erased account."));

            var session = await sessionRepository.GetPublishedAsync(enrollment.TrainingSessionId, cancellationToken);

            // A refusal here is a session under way: that seat is history, not a seat to give back.
            if (session is not null)
            {
                EnrollmentDomainService.WithdrawTheErasedAccount(session, enrollment, now, integrationEvent.ErasedAt).Switch(
                    () => sessionRepository.Update(session),
                    _ => CloseTheRequest(session, enrollment, now));
            }

            // Nobody is left to catch up on a class, even one missed in a session that is over (ADR 0200).
            var open = await makeUpRepository.GetOpenByEnrollmentAsync(enrollment.Id, cancellationToken);
            await MakeUpChange.CloseAsync(open, makeUpRepository, sessionRepository, now, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    // The seat is history, but nobody is left to hear an answer to a request for a break (ADR 0199).
    private void CloseTheRequest(TrainingSession session, Enrollment enrollment, DateTimeOffset now)
    {
        if (enrollment.ParticipationBreaks.LastOrDefault() is { IsPending: true })
        {
            EnrollmentDomainService.RetractBreak(session, enrollment, now).Switch(() => enrollmentRepository.Update(enrollment), _ => { });
        }
    }
}
