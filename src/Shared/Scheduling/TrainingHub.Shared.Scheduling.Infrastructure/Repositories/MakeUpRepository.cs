using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <summary>
/// Reads and writes make-ups through EF Core.
/// </summary>
public sealed class MakeUpRepository(SchedulingDbContext schedulingDbContext) : IMakeUpRepository
{
    /// <inheritdoc />
    public async Task<MakeUp?> GetByIdAsync(MakeUpId id, CancellationToken cancellationToken = default)
        => await schedulingDbContext.MakeUps
            .FirstOrDefaultAsync(makeUp => makeUp.Id == id, cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<MakeUp>> GetByAbsenceAsync(
        EnrollmentId enrollmentId, TrainingOccurrenceId missedOccurrenceId, CancellationToken cancellationToken = default)
        => await schedulingDbContext.MakeUps
            .Where(makeUp => makeUp.EnrollmentId == enrollmentId && makeUp.MissedOccurrenceId == missedOccurrenceId)
            .OrderBy(makeUp => makeUp.RequestedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<MakeUp>> GetOpenByEnrollmentAsync(
        EnrollmentId enrollmentId, CancellationToken cancellationToken = default)
        => await schedulingDbContext.MakeUps
            .Where(makeUp => makeUp.EnrollmentId == enrollmentId
                             && (makeUp.Status == MakeUpStatus.Requested || makeUp.Status == MakeUpStatus.Proposed
                                 || makeUp.Status == MakeUpStatus.Booked))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<MakeUp>> GetByHostSessionAsync(
        TrainingSessionId hostSessionId, CancellationToken cancellationToken = default)
        => await schedulingDbContext.MakeUps
            .Where(makeUp => makeUp.Host!.TrainingSessionId == hostSessionId
                             && (makeUp.Status == MakeUpStatus.Proposed || makeUp.Status == MakeUpStatus.Booked))
            .OrderBy(makeUp => makeUp.RequestedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<MakeUp>> GetProposedToAsync(
        UserId participant, TrainingSessionId hostSessionId, CancellationToken cancellationToken = default)
        => await schedulingDbContext.MakeUps
            .Where(makeUp => makeUp.Status == MakeUpStatus.Proposed && makeUp.Host!.TrainingSessionId == hostSessionId
                             && schedulingDbContext.Enrollments.Any(
                                 enrollment => enrollment.Id == makeUp.EnrollmentId && enrollment.Participant == participant))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<TrainingSessionId>> GetHostsOfLapsedProposalsAsync(
        DateTimeOffset now, CancellationToken cancellationToken = default)
        => await schedulingDbContext.MakeUps
            .Where(makeUp => makeUp.Status == MakeUpStatus.Proposed && makeUp.ConfirmBy <= now)
            .Select(makeUp => makeUp.Host!.TrainingSessionId)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public void Add(MakeUp makeUp) => schedulingDbContext.MakeUps.Add(makeUp);

    /// <inheritdoc />
    public void Update(MakeUp makeUp) => schedulingDbContext.MarkRootAsChanged(makeUp);
}
