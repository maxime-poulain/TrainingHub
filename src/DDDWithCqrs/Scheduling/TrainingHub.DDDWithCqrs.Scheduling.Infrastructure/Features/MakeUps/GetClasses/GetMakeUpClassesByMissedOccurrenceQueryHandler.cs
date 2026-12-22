using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.GetClasses;
using TrainingHub.Shared;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.MakeUps.GetClasses;

/// <summary>Runs <see cref="GetMakeUpClassesByMissedOccurrenceQuery"/> through the reading both stacks share.</summary>
/// <param name="makeUps">The reading.</param>
/// <param name="caller">The caller.</param>
public sealed class GetMakeUpClassesByMissedOccurrenceQueryHandler(IMakeUpQuery makeUps, ICurrentUserService caller)
    : IQueryHandler<GetMakeUpClassesByMissedOccurrenceQuery, PagedResult<MakeUpClassDto>?>
{
    /// <inheritdoc />
    public async ValueTask<PagedResult<MakeUpClassDto>?> Handle(
        GetMakeUpClassesByMissedOccurrenceQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        return await makeUps.GetClassesAsync(caller, request.EnrollmentId, request.TrainingOccurrenceId, request.Paging, cancellationToken);
    }
}
