using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// An enrollment repository that stores nothing and gives fixed answers to the questions enrolling asks.
/// </summary>
/// <remarks>
/// What <c>EnrollmentDomainService</c> asks before deciding is whether the member already holds a
/// seat or was refused in this session. Answering <see langword="false"/> while a seat is held is also how
/// a test plays the request that asked a moment before another one committed.
/// </remarks>
/// <param name="holdsASeat">The answer to whether the member already holds a seat.</param>
/// <param name="wasRefused">Whether the trainer refused the member in this session.</param>
/// <param name="holdsAMakeUpPlace">Whether the member already has a make-up place in the class.</param>
public sealed class EnrollmentQuestions(bool holdsASeat = false, bool wasRefused = false, bool holdsAMakeUpPlace = false) : IEnrollmentRepository
{
    /// <inheritdoc />
    public Task<Enrollment?> GetByIdAsync(EnrollmentId id, CancellationToken cancellationToken = default)
        => Task.FromResult<Enrollment?>(null);

    /// <inheritdoc />
    public Task<IReadOnlyList<Enrollment>> GetConfirmedByParticipantAsync(UserId participant, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Enrollment>>([]);

    /// <inheritdoc />
    public Task<PagedResult<Enrollment>> GetDisciplinePageByParticipantAsync(
        UserId participant,
        PageRequest paging,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("No test reads a page through this repository.");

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
    public Task<IReadOnlyList<Enrollment>> GetWithAccommodationsBySessionAsync(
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
    public Task<bool> WasRefusedAsync(
        TrainingSessionId trainingSessionId,
        UserId participant,
        CancellationToken cancellationToken = default)
        => Task.FromResult(wasRefused);

    /// <inheritdoc />
    public Task<bool> HoldsAMakeUpPlaceAsync(
        TrainingOccurrenceId occurrenceId,
        UserId participant,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
        => Task.FromResult(holdsAMakeUpPlace);

    /// <inheritdoc />
    public Task<IReadOnlyList<Enrollment>> GetGuestsAsync(
        IReadOnlyCollection<EnrollmentId> ids, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<Enrollment>>([]);

    /// <inheritdoc />
    public void Add(Enrollment enrollment)
    {
    }

    /// <inheritdoc />
    public void Update(Enrollment enrollment)
    {
    }

    /// <inheritdoc />
    public Task<bool> AcceptConcurrentInvitationAsync(Enrollment enrollment, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("No test withdraws through this repository.");

    /// <inheritdoc />
    public Task<(int Reconfirmed, int Pending)> CountRepliesAsync(
        TrainingSessionId sessionId, FirstScheduleId scheduleId, CancellationToken cancellationToken) => throw new NotSupportedException();
}
