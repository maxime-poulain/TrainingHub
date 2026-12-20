using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.OfferedSessions.GetByTrainingId;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Infrastructure.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Infrastructure.Offer;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.OfferedSessions.GetByTrainingId;

/// <summary>
/// Reads one page of a training's offered sessions, columns projected, through the selection and
/// the order the layered stack's repository uses too (ADR 0128).
/// </summary>
/// <param name="schedulingDbContext">The Scheduling context, read and never written here.</param>
/// <param name="timeProvider">The clock, read once.</param>
public sealed class GetOfferedSessionsByTrainingIdQueryHandler(
    SchedulingDbContext schedulingDbContext,
    TimeProvider timeProvider)
    : IQueryHandler<GetOfferedSessionsByTrainingIdQuery, PagedResult<OfferedSessionDto>>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page; empty for a training with no offered session.</returns>
    public async ValueTask<PagedResult<OfferedSessionDto>> Handle(
        GetOfferedSessionsByTrainingIdQuery request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = timeProvider.GetUtcNow();
        return await schedulingDbContext.TrainingSessions
            .AsNoTracking()
            .OfferedFor(TrainingId.Create(request.TrainingId), now)
            .ToPagedResultAsync(OfferedSessionProjections.ToOfferedDtoExpression(now), request.Paging, cancellationToken);
    }
}
