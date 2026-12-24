using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Accommodations;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDD.Scheduling.Application.Services.TrainerReplacementServices;

/// <inheritdoc />
public sealed class TrainerReplacementApplicationService(
    TrainerReplacementChange change, OccurrenceCancellationChange cancellation, OccurrenceVenueChange venue,
    IReplacementScheduleQuery schedule, ITrainingSessionRepository sessions, IEnrollmentRepository enrollments,
    ICurrentUserService caller, IAccountNameStore accounts, TimeProvider clock)
    : ITrainerReplacementApplicationService
{
    /// <inheritdoc />
    public Task<PagedResult<ReplacementSessionDto>> GetAsync(bool administration, PageRequest paging, CancellationToken cancellationToken)
        => schedule.GetAsync(administration, paging, cancellationToken);

    /// <inheritdoc />
    public async Task<PagedResult<AccommodationRequestDto>?> GetAccommodationRequestsAsync(
        Guid trainingSessionId, bool administration, PageRequest paging, CancellationToken cancellationToken)
    {
        var trainer = administration ? null : TrainerId.Create(caller.TrainerId);
        var session = await OwnTrainingSessionChange.FindForAccommodationsAsync(sessions, trainer, trainingSessionId, cancellationToken);
        if (session is null)
        {
            return null;
        }

        var asking = await enrollments.GetWithAccommodationsBySessionAsync(session.Id, cancellationToken);
        return await AccommodationProjections.RequestsAsync(
            session, asking, trainer, accounts, clock.GetUtcNow(), paging, cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result> ProposeAsync(ReplacementProposalRequest request, bool administration, CancellationToken cancellationToken)
        => change.ProposeAsync(request, administration, cancellationToken);

    /// <inheritdoc />
    public Task<Result> TakeBackAbsenceAsync(OwnClassRequest request, bool administration, CancellationToken cancellationToken)
        => change.TakeBackAbsenceAsync(request, administration, cancellationToken);

    /// <inheritdoc />
    public Task<Result> RequestReturnAsync(OwnClassRequest request, CancellationToken cancellationToken)
        => change.RequestReturnAsync(request, cancellationToken);

    /// <inheritdoc />
    public Task<Result> GiveUpAsync(OwnClassRequest request, CancellationToken cancellationToken)
        => change.GiveUpAsync(request, cancellationToken);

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
