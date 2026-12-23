using System.Collections;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <summary>
/// Reads and writes enrollments through EF Core.
/// </summary>
public sealed class EnrollmentRepository(SchedulingDbContext schedulingDbContext) : IEnrollmentRepository
{
    // What the save of an invitation writes on the enrollment's row: the invitation, and the two
    // columns every save writes.
    private static readonly string[] WrittenWithAnInvitation =
        [nameof(Enrollment.InvitedScheduleId), nameof(Enrollment.ModifiedOn), nameof(Enrollment.RowVersion)];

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
        => await schedulingDbContext.ParticipantsOf(trainingSessionId)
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
    public async Task<bool> HoldsAMakeUpPlaceAsync(
        TrainingOccurrenceId occurrenceId,
        UserId participant,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => await schedulingDbContext.MakeUps
            .AnyAsync(
                makeUp => makeUp.Host!.TrainingOccurrenceId == occurrenceId
                          && (makeUp.Status == MakeUpStatus.Booked
                              || (makeUp.Status == MakeUpStatus.Proposed && makeUp.ConfirmBy > now))
                          && schedulingDbContext.Enrollments.Any(
                              enrollment => enrollment.Id == makeUp.EnrollmentId && enrollment.Participant == participant),
                cancellationToken)
            .ConfigureAwait(false);

    /// <inheritdoc />
    public void Add(Enrollment enrollment) => schedulingDbContext.Enrollments.Add(enrollment);

    /// <inheritdoc />
    public void Update(Enrollment enrollment) => schedulingDbContext.MarkRootAsChanged(enrollment);

    /// <inheritdoc />
    public async Task<bool> AcceptConcurrentInvitationAsync(Enrollment enrollment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(enrollment);

        // The stored enrollment is read as a second object: a tracking query would hand back the one
        // that carries the withdrawal.
        var storedEnrollment = await schedulingDbContext.Enrollments.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == enrollment.Id, cancellationToken)
            .ConfigureAwait(false);
        if (storedEnrollment is null)
        {
            return false;
        }

        var entry = schedulingDbContext.Entry(enrollment);
        var stored = schedulingDbContext.Entry(storedEnrollment).CurrentValues;
        var changed = ChangedSince(entry.OriginalValues, stored);
        PropertyEntry[] written = [.. WrittenWithAnInvitation.Select(entry.Property)];
        var invitation = entry.Property(item => item.InvitedScheduleId);
        if (!changed.Contains(invitation.Metadata) || !changed.IsSubsetOf(written.Select(column => column.Metadata)))
        {
            return false;
        }

        // The next save is checked against the version the invitation left, and against no other.
        foreach (var column in written)
        {
            column.OriginalValue = stored[column.Metadata];
        }

        invitation.CurrentValue = storedEnrollment.InvitedScheduleId;
        return true;
    }

    // Read off the model rather than listed, so that a column added later is compared as well.
    private static HashSet<IPropertyBase> ChangedSince(PropertyValues read, PropertyValues stored)
        => [
            .. stored.Properties.Where(property => !property.GetValueComparer().Equals(read[property], stored[property])),
            .. stored.ComplexCollectionProperties.Where(history => !Items(read[history]).SequenceEqual(Items(stored[history]))),
        ];

    private static IEnumerable<object?> Items(IList? history) => history?.Cast<object?>() ?? [];

    /// <inheritdoc />
    public Task<(int Reconfirmed, int Pending)> CountRepliesAsync(
        TrainingSessionId sessionId, FirstScheduleId scheduleId, CancellationToken cancellationToken) =>
        schedulingDbContext.CountRepliesAsync(sessionId, scheduleId, cancellationToken);
}
