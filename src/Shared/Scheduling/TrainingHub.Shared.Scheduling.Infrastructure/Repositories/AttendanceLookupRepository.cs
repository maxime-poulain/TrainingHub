using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <inheritdoc />
public sealed class AttendanceLookupRepository(SchedulingDbContext schedulingDbContext) : IAttendanceLookupRepository
{
    /// <inheritdoc />
    public IAsyncEnumerable<RecordedAttendance> GetRecordedAsync(
        IReadOnlyCollection<UserId> participants, CancellationToken cancellationToken)
        => schedulingDbContext.GetRecordedAsync(participants, cancellationToken);

    /// <inheritdoc />
    public IAsyncEnumerable<RecordedTeaching> GetTeachingAsync(DateOnly day, CancellationToken cancellationToken)
        => schedulingDbContext.GetTeachingAsync(day, cancellationToken);

    /// <inheritdoc />
    public IAsyncEnumerable<PendingAbsence> GetPendingAbsencesAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => schedulingDbContext.GetPendingAbsencesAsync(now, cancellationToken);

    /// <inheritdoc />
    public IAsyncEnumerable<PendingReview> GetPendingReviewsAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => schedulingDbContext.GetPendingReviewsAsync(now, cancellationToken);
}
