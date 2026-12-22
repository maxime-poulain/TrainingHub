using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// The participants of a session as its trainer reads them, for both stacks.
/// </summary>
/// <remarks>
/// Each enrollment, and the name its account states, read now and in one batch from the store the
/// name lives in: never from a token, never copied onto the enrollment, so a participant who
/// changes their name is read under the new one (ADR 0126, ADR 0127).
/// </remarks>
public static class SessionParticipantProjections
{
    /// <summary>
    /// Names each enrollment of one page of a session's participants.
    /// </summary>
    /// <param name="enrollments">The page of the session's confirmed enrollments.</param>
    /// <param name="accountNames">Where the names live.</param>
    /// <param name="session">The session of the caller.</param>
    /// <param name="trainer">The caller, who may only replace the responsible trainer.</param>
    /// <param name="titles">Training names for the selected roster.</param>
    /// <param name="exclusions">Amounts for the excluded participants on this page.</param>
    /// <param name="now">The time of the read.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The same page, each enrollment named, in the order given.</returns>
    public static async Task<PagedResult<SessionParticipantDto>> ToParticipantsAsync(
        this PagedResult<Enrollment> enrollments,
        IAccountNameStore accountNames,
        TrainingSession session,
        TrainerId trainer,
        ITrainingTitleQuery titles,
        IExclusionRefundQuery exclusions,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollments);
        ArgumentNullException.ThrowIfNull(accountNames);

        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(titles);
        ArgumentNullException.ThrowIfNull(exclusions);
        var amounts = await enrollments.RefundsAsync(exclusions, cancellationToken);
        var title = (await titles.FindTitlesAsync([session.TrainingId.Value], cancellationToken))
            .GetValueOrDefault(session.TrainingId.Value);
        var canRefuse = session.Status == TrainingSessionStatus.Published
            && session.Occurrences.All(occurrence => occurrence.FirstStart > now);
        var inProgress = !canRefuse && session.Status == TrainingSessionStatus.Published
            && session.Occurrences.Any(day => day.Schedule.EndsAt > now);
        var names = await accountNames.FindManyAsync(
            [.. enrollments.Items.Select(enrollment => enrollment.Participant.Value).Distinct()],
            cancellationToken);

        var yetToBegin = ParticipationBreak.YetToBeginIn(session, now);
        return enrollments.Map(enrollment =>
        {
            names.TryGetValue(enrollment.Participant.Value, out var name);
            var hasCase = enrollment.Status == EnrollmentStatus.Excluded
                || (enrollment.Status == EnrollmentStatus.Confirmed && inProgress);

            // A request taken back is no longer the trainer's business.
            var status = enrollment.ParticipationBreaks.LastOrDefault()?.StatusWith(yetToBegin);
            var lastBreak = status == ParticipationBreakStatus.Retracted ? null : enrollment.ParticipationBreaks.LastOrDefault();

            return new SessionParticipantDto
            {
                EnrollmentId = enrollment.Id.Value,
                CanRefuse = canRefuse && enrollment.Status == EnrollmentStatus.Confirmed,
                Discipline = name is not null && hasCase
                    ? enrollment.ToDisciplineCase(session, title, now, amounts)
                    : null,
                Firstname = name?.Firstname,
                Lastname = name?.Lastname,
                Seat = enrollment.Seat.Name,
                ChangedSeats = ChangedSeatsOf(enrollment),
                DeclinedOccurrences = [.. enrollment.DeclinedOccurrences.Select(declined => declined.TrainingOccurrenceId.Value)],
                OnBreakOccurrences = [.. session.Occurrences.Select(day => day.Id)
                    .Where(day => enrollment.IsOnBreakFor(day) && !enrollment.HasDeclined(day)).Select(day => day.Value)],
                ParticipationBreak = lastBreak?.ToDto(yetToBegin, session.Occurrences
                    .Where(day => !day.AwaitsNewDate && enrollment.SeatExpectedOn(day.Id) is not null)
                    .Select(day => (day.Id, day.Schedule.StartsAt))),
                CanDecideBreak = trainer == session.TrainerId && session.Status == TrainingSessionStatus.Published
                    && enrollment.Status == EnrollmentStatus.Confirmed && lastBreak is { IsPending: true },
                EnrolledAt = enrollment.EnrolledAt
            };
        });
    }

    // The occurrences held in another seat than the one enrolled in: the last change made for each occurrence,
    // kept only where it did not bring the participant back.
    private static List<ParticipantSeatDto> ChangedSeatsOf(Enrollment enrollment)
        =>
        [
            .. enrollment.SeatChanges
                .Select(change => change.TrainingOccurrenceId)
                .Distinct()
                .Select(occurrence => (Occurrence: occurrence, Seat: enrollment.SeatHeldOn(occurrence)))
                .Where(held => held.Seat is not null && held.Seat != enrollment.Seat)
                .Select(held => new ParticipantSeatDto
                {
                    TrainingOccurrenceId = held.Occurrence.Value,
                    Seat = held.Seat!.Name
                })
        ];
}
