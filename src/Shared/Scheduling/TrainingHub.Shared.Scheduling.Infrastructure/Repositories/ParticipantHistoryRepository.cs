using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

/// <inheritdoc />
public sealed class ParticipantHistoryRepository(SchedulingDbContext schedulingDbContext) : IParticipantHistoryRepository
{
    /// <inheritdoc />
    public Task<IReadOnlyCollection<UserId>> FindEnrolledAsync(
        IReadOnlyCollection<UserId> participants, DateTimeOffset now, CancellationToken cancellationToken)
        => schedulingDbContext.FindEnrolledAsync(participants, now, cancellationToken);

    /// <inheritdoc />
    public IAsyncEnumerable<ParticipantAssessment> GetAssessmentsAsync(
        UserId participant, DateTimeOffset now, CancellationToken cancellationToken)
        => schedulingDbContext.GetAssessmentsAsync(participant, now, cancellationToken);
}
