using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <inheritdoc />
/// <remarks>
/// Two reads, the enrollment then its session's delivery, narrowed by the one rule both stacks'
/// reads use. Nothing is tracked: this runs in the scope the delivery worker opened.
/// </remarks>
public sealed class EnrollmentAccessQuery(SchedulingDbContext schedulingDbContext, TimeProvider timeProvider) : IEnrollmentAccessQuery
{
    /// <inheritdoc />
    public async Task<SessionAccessDto?> GetByEnrollmentIdAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
    {
        if (await ReadAsync(enrollmentId, cancellationToken).ConfigureAwait(false) is not var (enrollment, session))
        {
            return null;
        }

        // Every kind of seat held over the occurrences that still have a date: both, for a participant
        // who changed the seat of some of them (ADR 0142). A former slot gives no way in (ADR 0186),
        // an occurrence missed on break gives none (ADR 0199), and one held elsewhere gives its own (ADR 0195).
        return SessionAccess.For(
            enrollment.Status.Name,
            [.. session.Occurrences.Where(occurrence => !occurrence.AwaitsNewDate)
                .Select(occurrence => (Seat: enrollment.SeatExpectedOn(occurrence.Id), occurrence.ReplacementVenue))
                .Where(day => day.Seat is not null && (day.Seat == DeliveryChoice.Remote || day.ReplacementVenue is null))
                .Select(day => day.Seat!.Name).Distinct()],
            SessionAccess.Of(session.Delivery));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MovedClassDto>> GetMovedClassesAsync(Guid enrollmentId, CancellationToken cancellationToken = default)
        => await ReadAsync(enrollmentId, cancellationToken).ConfigureAwait(false) is not var (enrollment, session)
            || enrollment.Status != EnrollmentStatus.Confirmed
            ? []
            : [.. session.Occurrences
                .Where(occurrence => !occurrence.AwaitsNewDate && occurrence.ReplacementVenue is not null
                    && enrollment.SeatExpectedOn(occurrence.Id) == DeliveryChoice.Onsite)
                .OrderBy(occurrence => occurrence.Schedule.StartsAt)
                .Select(occurrence => new MovedClassDto(occurrence.Id.Value, new MovedClassNotice(
                    new NoticeSchedule(occurrence.Schedule.StartsAt, occurrence.Schedule.EndsAt),
                    SessionAccess.OnsiteAt(occurrence.ReplacementVenue!.Location).ToNotice())))];

    // The enrollment and its session, while the holder still takes part.
    private async Task<(Enrollment Enrollment, TrainingSession Session)?> ReadAsync(Guid enrollmentId, CancellationToken cancellationToken)
    {
        var id = EnrollmentId.Create(enrollmentId);

        var enrollment = await schedulingDbContext.Enrollments
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (enrollment is null)
        {
            return null;
        }

        var session = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.Id == enrollment.TrainingSessionId, cancellationToken)
            .ConfigureAwait(false);

        if (session is null || !enrollment.Status.IsActiveAt(session.Status, session.LastScheduledEnd, timeProvider.GetUtcNow()))
        {
            return null;
        }

        return (enrollment, session);
    }
}
