using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// An enrollment repository that stores nothing and answers the one question enrolling asks with a
/// fixed answer.
/// </summary>
/// <remarks>
/// What <c>EnrollmentDomainService</c> asks before deciding is whether the member already holds a
/// seat; the rest answers empty. Answering <see langword="false"/> while a seat is held is also how
/// a test plays the request that asked a moment before another one committed.
/// </remarks>
/// <param name="holdsASeat">The answer to whether the member already holds a seat.</param>
public sealed class EnrollmentQuestions(bool holdsASeat = false) : IEnrollmentRepository
{
    /// <inheritdoc />
    public Task<Enrollment?> GetByIdAsync(EnrollmentId id, CancellationToken cancellationToken = default)
        => Task.FromResult<Enrollment?>(null);

    /// <inheritdoc />
    public Task<IReadOnlyList<Enrollment>> GetConfirmedByParticipantAsync(UserId participant, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Enrollment>>([]);

    /// <inheritdoc />
    public Task<PagedResult<Enrollment>> GetPageByParticipantAsync(
        UserId participant,
        PageRequest paging,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("No test reads a page through this repository.");

    /// <inheritdoc />
    public Task<IReadOnlyList<Enrollment>> GetConfirmedBySessionAsync(
        TrainingSessionId trainingSessionId,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Enrollment>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<Enrollment>> GetParticipantsBySessionAsync(
        TrainingSessionId trainingSessionId,
        CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Enrollment>>([]);

    /// <inheritdoc />
    public Task<PagedResult<Enrollment>> GetParticipantPageBySessionAsync(
        TrainingSessionId trainingSessionId,
        PageRequest paging,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("No test reads a page through this repository.");

    /// <inheritdoc />
    public Task<bool> HoldsASeatAsync(
        TrainingSessionId trainingSessionId,
        UserId participant,
        CancellationToken cancellationToken = default)
        => Task.FromResult(holdsASeat);

    /// <inheritdoc />
    public void Add(Enrollment enrollment)
    {
    }

    /// <inheritdoc />
    public void Update(Enrollment enrollment)
    {
    }
}
