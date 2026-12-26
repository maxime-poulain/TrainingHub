using Microsoft.EntityFrameworkCore;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackRights.GetByCurrentMember;
using TrainingHub.Shared;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.FeedbackRights.GetByCurrentMember;

/// <summary>
/// Reads what counts against the caller alone, at the instant they ask.
/// </summary>
/// <remarks>What has ended may still be stored until the next cleanup. The projection leaves it out.</remarks>
public sealed class GetFeedbackRightByCurrentMemberQueryHandler(
    SchedulingDbContext schedulingDbContext, ICurrentUserService currentUserService, TimeProvider timeProvider)
    : IQueryHandler<GetFeedbackRightByCurrentMemberQuery, FeedbackRightDto>
{
    /// <summary>
    /// Runs the query.
    /// </summary>
    /// <param name="request">The query.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The right, with nothing against a member who was never warned.</returns>
    public async ValueTask<FeedbackRightDto> Handle(
        GetFeedbackRightByCurrentMemberQuery request, CancellationToken cancellationToken)
    {
        var member = UserId.Create(currentUserService.UserId);
        var right = await schedulingDbContext.FeedbackRights.AsNoTracking()
            .FirstOrDefaultAsync(stored => stored.Id == member, cancellationToken);

        return FeedbackProjections.ToRightDto(right, timeProvider.GetUtcNow());
    }
}
