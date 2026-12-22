using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <summary>
/// Reads and writes enrollments through EF Core.
/// </summary>
public sealed class EnrollmentRepository(SchedulingDbContext schedulingDbContext) : IEnrollmentRepository
{
    /// <inheritdoc />
    public async Task<Enrollment?> GetByIdAsync(EnrollmentId id, CancellationToken cancellationToken = default)
        => await schedulingDbContext.Enrollments
            .FirstOrDefaultAsync(enrollment => enrollment.Id == id, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Enrollment>> GetGuestsAsync(
        IReadOnlyCollection<EnrollmentId> ids, CancellationToken cancellationToken = default)
        => ids.Count == 0
            ? []
            : await schedulingDbContext.Enrollments
                .Where(enrollment => ids.Contains(enrollment.Id))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Enrollment>> GetConfirmedByParticipantAsync(
        UserId participant,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.Enrollments
            .Where(enrollment => enrollment.Participant == participant
                                 && enrollment.Status == EnrollmentStatus.Confirmed)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<PagedResult<Enrollment>> GetDisciplinePageByParticipantAsync(
        UserId participant,
        PageRequest paging,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.ForDiscipline(participant, now)
            .NewestFirst<Enrollment, EnrollmentId>()
            .ToPagedResultAsync(paging, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<PagedResult<Enrollment>> GetPageByParticipantAsync(
        UserId participant,
        PageRequest paging,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.VisibleEnrollments(now)
            .Where(enrollment => enrollment.Participant == participant)
            .NewestFirst<Enrollment, EnrollmentId>()
            .ToPagedResultAsync(paging, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Enrollment>> GetConfirmedBySessionAsync(
        TrainingSessionId trainingSessionId,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.Enrollments
            .Where(enrollment => enrollment.TrainingSessionId == trainingSessionId
                                 && enrollment.Status == EnrollmentStatus.Confirmed)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Enrollment>> GetWithAccommodationsBySessionAsync(
        TrainingSessionId trainingSessionId,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.Enrollments
            .Where(enrollment => enrollment.TrainingSessionId == trainingSessionId
                                 && enrollment.Status == EnrollmentStatus.Confirmed
                                 && enrollment.AccommodationRequest != null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Enrollment>> GetParticipantsBySessionAsync(
        TrainingSessionId trainingSessionId,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.Enrollments
            .Where(enrollment => enrollment.TrainingSessionId == trainingSessionId
                                 && (enrollment.Status == EnrollmentStatus.Confirmed
                                     || enrollment.Status == EnrollmentStatus.Left
                                     || enrollment.Status == EnrollmentStatus.Canceled
                                     || enrollment.Status == EnrollmentStatus.Excluded))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<PagedResult<Enrollment>> GetParticipantPageBySessionAsync(
        TrainingSessionId trainingSessionId,
        PageRequest paging,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.VisibleEnrollments(now)
            .Where(enrollment => enrollment.TrainingSessionId == trainingSessionId
                                 && (enrollment.Status == EnrollmentStatus.Confirmed
                                     || enrollment.Status == EnrollmentStatus.Canceled
                                     || enrollment.Status == EnrollmentStatus.Excluded))
            .NewestFirst<Enrollment, EnrollmentId>()
            .ToPagedResultAsync(paging, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<bool> HoldsASeatAsync(
        TrainingSessionId trainingSessionId,
        UserId participant,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.Enrollments
            .AnyAsync(
                enrollment => enrollment.TrainingSessionId == trainingSessionId
                              && enrollment.Participant == participant
                              && enrollment.Status == EnrollmentStatus.Confirmed,
                cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<bool> WasRefusedAsync(
        TrainingSessionId trainingSessionId,
        UserId participant,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.Enrollments
            .AnyAsync(
                enrollment => enrollment.TrainingSessionId == trainingSessionId
                              && enrollment.Participant == participant
                              && enrollment.Status == EnrollmentStatus.Refused,
                cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public void Add(Enrollment enrollment) => schedulingDbContext.Enrollments.Add(enrollment);

    /// <inheritdoc />
    public void Update(Enrollment enrollment) => schedulingDbContext.MarkRootAsChanged(enrollment);

    /// <inheritdoc />
    public Task<(int Reconfirmed, int Pending)> CountRepliesAsync(
        TrainingSessionId sessionId, FirstScheduleId scheduleId, CancellationToken cancellationToken) =>
        schedulingDbContext.CountRepliesAsync(sessionId, scheduleId, cancellationToken);
}
