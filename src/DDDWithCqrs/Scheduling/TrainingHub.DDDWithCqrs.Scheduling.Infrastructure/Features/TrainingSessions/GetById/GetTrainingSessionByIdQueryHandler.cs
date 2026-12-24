using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.GetById;
using TrainingHub.Shared;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainingSessions.GetById;

/// <summary>
/// Reads one training session, and only if the caller is its trainer.
/// </summary>
/// <remarks>
/// The clause on the trainer is part of the query rather than a check after it: a session that is
/// somebody else's is not found, so nothing is read before being refused and the answer carries
/// no trace of it. The action turns the null into a 404 — not a 403, which would confirm that the
/// identifier names something real.
/// <para>
/// The columns are projected straight into the read model and nothing is tracked: no aggregate is
/// loaded to be read.
/// </para>
/// </remarks>
/// <param name="schedulingDbContext">The Scheduling context, read and never written here.</param>
/// <param name="currentUserService">The caller, as a trainer.</param>
/// <param name="timeProvider">The clock, for the seats held at the instant of the read.</param>
public sealed class GetTrainingSessionByIdQueryHandler(
    SchedulingDbContext schedulingDbContext,
    ICurrentUserService currentUserService,
    TimeProvider timeProvider)
    : IQueryHandler<GetTrainingSessionByIdQuery, TrainingSessionDto?>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The session, or <see langword="null"/> when the caller has no such session.</returns>
    public async ValueTask<TrainingSessionDto?> Handle(
        GetTrainingSessionByIdQuery request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var trainingSessionId = TrainingSessionId.Create(request.Id);
        var trainerId = TrainerId.Create(currentUserService.TrainerId);

        var dto = await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .Where(session => session.Id == trainingSessionId && session.TrainerId == trainerId)
            .Select(TrainingSessionProjections.ToDtoExpression(timeProvider.GetUtcNow()))
            .FirstOrDefaultAsync(cancellationToken);

        if (dto is null)
        {
            return null;
        }

        var (reconfirmed, pending) = await schedulingDbContext.CountRepliesAsync(
            trainingSessionId, FirstScheduleId.Create(dto.FirstScheduleId), cancellationToken);
        return dto with { ReconfirmedCount = reconfirmed, PendingCount = pending };
    }
}
