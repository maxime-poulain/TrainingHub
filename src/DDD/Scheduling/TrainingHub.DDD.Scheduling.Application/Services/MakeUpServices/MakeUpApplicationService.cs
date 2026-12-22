using TrainingHub.Shared;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;

namespace TrainingHub.DDD.Scheduling.Application.Services.MakeUpServices;

/// <inheritdoc />
public sealed class MakeUpApplicationService(MakeUpChange change, IMakeUpQuery makeUps, ICurrentUserService caller)
    : IMakeUpApplicationService
{
    /// <inheritdoc />
    public async Task<Result<Guid>> CreateRequestAsync(MakeUpRequest request, CancellationToken cancellationToken = default)
    {
        var id = MakeUpId.Generate();
        var result = await change.RequestAsync(id, request, cancellationToken);

        return result.Match(() => Result<Guid>.Success(id.Value), Result<Guid>.Failure);
    }

    /// <inheritdoc />
    public Task<PagedResult<MakeUpClassDto>?> GetClassesAsync(
        Guid enrollmentId, Guid trainingOccurrenceId, PageRequest paging, CancellationToken cancellationToken = default)
        => makeUps.GetClassesAsync(caller, enrollmentId, trainingOccurrenceId, paging, cancellationToken);

    /// <inheritdoc />
    public Task<PagedResult<MakeUpRequestDto>> GetRequestsAsync(PageRequest paging, CancellationToken cancellationToken = default)
        => makeUps.GetForTrainerAsync(caller, paging, cancellationToken);

    /// <inheritdoc />
    public Task<Result> ProposeAsync(Guid makeUpId, MakeUpClassRequest host, CancellationToken cancellationToken = default)
        => change.ProposeAsync(makeUpId, host, cancellationToken);

    /// <inheritdoc />
    public Task<Result> RefuseAsync(Guid makeUpId, CancellationToken cancellationToken = default)
        => change.RefuseAsync(makeUpId, cancellationToken);

    /// <inheritdoc />
    public Task<Result> ConfirmAsync(Guid makeUpId, MakeUpConfirmationRequest request, CancellationToken cancellationToken = default)
        => change.ConfirmAsync(makeUpId, request, cancellationToken);

    /// <inheritdoc />
    public Task<Result> CancelAsync(Guid makeUpId, CancellationToken cancellationToken = default)
        => change.CancelAsync(makeUpId, cancellationToken);
}
