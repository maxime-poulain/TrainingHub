using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.History;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.Enrollments.History;

/// <summary>Reads one participant's history directly from Scheduling.</summary>
public sealed class GetParticipantHistoryByParticipantIdQueryHandler(
    SchedulingDbContext schedulingDbContext,
    IAccountSearch accounts,
    IAccountNameStore names,
    ITrainerAccountQuery trainers,
    ITrainingTitleQuery trainingTitles,
    TimeProvider timeProvider)
    : IQueryHandler<GetParticipantHistoryByParticipantIdQuery, PagedResult<ParticipantHistoryEntryDto>>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<ParticipantHistoryEntryDto>> Handle(
        GetParticipantHistoryByParticipantIdQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await schedulingDbContext
            .GetAssessmentsAsync(UserId.Create(request.ParticipantId), timeProvider.GetUtcNow(), cancellationToken)
            .ToHistoryAsync(request.ParticipantId, request.Paging, accounts, names, trainers, trainingTitles, cancellationToken);
    }
}
