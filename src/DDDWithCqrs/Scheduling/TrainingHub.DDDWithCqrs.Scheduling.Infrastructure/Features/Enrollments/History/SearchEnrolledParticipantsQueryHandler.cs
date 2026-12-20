using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.History;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.History;

/// <summary>Matches namesakes against retained enrollments directly in Scheduling.</summary>
public sealed class SearchEnrolledParticipantsQueryHandler(
    SchedulingDbContext schedulingDbContext,
    IAccountSearch accounts,
    TimeProvider timeProvider)
    : IQueryHandler<SearchEnrolledParticipantsQuery, PagedResult<EnrolledParticipantDto>>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<EnrolledParticipantDto>> Handle(
        SearchEnrolledParticipantsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await ParticipantHistoryProjections.SearchAsync(
            request.Firstname, request.Lastname, request.Paging, accounts, timeProvider.GetUtcNow(),
            schedulingDbContext.FindEnrolledAsync,
            cancellationToken);
    }
}
