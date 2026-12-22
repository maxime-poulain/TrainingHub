using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.GetByCurrentTrainer;
using TrainingHub.Shared;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.MakeUps.GetByCurrentTrainer;

/// <summary>Runs <see cref="GetMakeUpRequestsByCurrentTrainerQuery"/> through the reading both stacks share.</summary>
/// <param name="makeUps">The reading.</param>
/// <param name="caller">The caller.</param>
public sealed class GetMakeUpRequestsByCurrentTrainerQueryHandler(IMakeUpQuery makeUps, ICurrentUserService caller)
    : IQueryHandler<GetMakeUpRequestsByCurrentTrainerQuery, PagedResult<MakeUpRequestDto>>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<MakeUpRequestDto>> Handle(
        GetMakeUpRequestsByCurrentTrainerQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await makeUps.GetForTrainerAsync(caller, request.Paging, cancellationToken);
    }
}
