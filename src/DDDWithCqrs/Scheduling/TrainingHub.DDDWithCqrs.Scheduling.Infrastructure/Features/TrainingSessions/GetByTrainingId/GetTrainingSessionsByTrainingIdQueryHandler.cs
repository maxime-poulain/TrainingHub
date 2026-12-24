using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetByTrainingId;
using TrainingHub.Shared;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainingSessions.GetByTrainingId;

/// <summary>
/// Reads one page of the caller's sessions of a training, newest first, columns projected.
/// </summary>
/// <remarks>
/// The clause on the trainer is part of the query, so somebody else's training answers an empty
/// page rather than their sessions (ADR 0122).
/// </remarks>
/// <param name="schedulingDbContext">The Scheduling context, read and never written here.</param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="timeProvider">The clock, for the seats held at the instant of the read.</param>
public sealed class GetTrainingSessionsByTrainingIdQueryHandler(
    SchedulingDbContext schedulingDbContext,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider)
    : IQueryHandler<GetTrainingSessionsByTrainingIdQuery, PagedResult<TrainingSessionDto>>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page.</returns>
    public async ValueTask<PagedResult<TrainingSessionDto>> Handle(
        GetTrainingSessionsByTrainingIdQuery request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var trainingId = TrainingId.Create(request.TrainingId);
        var trainerId = TrainerId.Create(currentUserService.TrainerId);

        return await schedulingDbContext.TrainingSessions
            .Where(session => session.TrainingId == trainingId && session.TrainerId == trainerId)
            .NewestFirst<TrainingSession, TrainingSessionId>()
            .ToPagedResultAsync(TrainingSessionProjections.ToDtoExpression(timeProvider.GetUtcNow()), request.Paging, cancellationToken);
    }
}
