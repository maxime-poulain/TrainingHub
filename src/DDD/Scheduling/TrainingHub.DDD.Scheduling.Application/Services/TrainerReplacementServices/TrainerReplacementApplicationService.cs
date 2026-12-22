using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDD.Scheduling.Application.Services.TrainerReplacementServices;

/// <inheritdoc />
public sealed class TrainerReplacementApplicationService(
    TrainerReplacementChange change, OccurrenceCancellationChange cancellation, OccurrenceVenueChange venue,
    IReplacementScheduleQuery schedule)
    : ITrainerReplacementApplicationService
{
    /// <inheritdoc />
    public Task<PagedResult<ReplacementSessionDto>> GetAsync(bool administration, PageRequest paging, CancellationToken cancellationToken)
        => schedule.GetAsync(administration, paging, cancellationToken);

    /// <inheritdoc />
    public Task<Result> ProposeAsync(ReplacementProposalRequest request, bool administration, CancellationToken cancellationToken)
        => change.ProposeAsync(request, administration, cancellationToken);

    /// <inheritdoc />
    public Task<Result> PostponeAsync(PostponeOccurrenceRequest request, bool administration, CancellationToken cancellationToken)
        => change.PostponeAsync(request, administration, cancellationToken);

    /// <inheritdoc />
    public Task<Result> CancelOccurrenceAsync(CancelOccurrenceRequest request, bool administration, CancellationToken cancellationToken)
        => cancellation.CancelAsync(request, administration, cancellationToken);

    /// <inheritdoc />
    public Task<Result> ChangeOccurrenceVenueAsync(ChangeOccurrenceVenueRequest request, bool administration, CancellationToken cancellationToken)
        => venue.ChangeAsync(request, administration, cancellationToken);

    /// <inheritdoc />
    public Task<Result> AnswerAsync(Guid trainingSessionId, Guid invitationId, bool accept, CancellationToken cancellationToken)
        => change.AnswerAsync(trainingSessionId, invitationId, accept, cancellationToken);
}
