using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.DDD.Scheduling.Application.Services.OfferedSessionServices;

/// <summary>
/// What anybody may read of a training's sessions before enrolling (ADR 0128).
/// </summary>
public interface IOfferedSessionApplicationService
{
    /// <summary>
    /// Reads one page of the sessions of a training that are offered now: published, open to
    /// newcomers, their enrollment not closed yet.
    /// </summary>
    /// <param name="trainingId">The training.</param>
    /// <param name="paging">The page asked for.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The page, the enrollment closing soonest first; empty for a training with none.</returns>
    Task<PagedResult<OfferedSessionDto>> GetByTrainingAsync(
        Guid trainingId,
        PageRequest paging,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Reads a training's offered sessions through the repository's named question, and maps them.
/// </summary>
/// <remarks>
/// Nobody is asked who the caller is: the read is the same for a visitor and a member, and the
/// clock is read once, so the page answers what is offered at one instant.
/// </remarks>
/// <param name="trainingSessionRepository">Where sessions are found.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class OfferedSessionApplicationService(
    ITrainingSessionRepository trainingSessionRepository,
    TimeProvider timeProvider)
    : IOfferedSessionApplicationService
{
    /// <inheritdoc />
    public async Task<PagedResult<OfferedSessionDto>> GetByTrainingAsync(
        Guid trainingId,
        PageRequest paging,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var page = await trainingSessionRepository.GetOfferedPageByTrainingAsync(
            TrainingId.Create(trainingId), now, paging, cancellationToken);

        var project = OfferedSessionProjections.ToOfferedDtoExpression(now).Compile();
        return page.Map(project);
    }
}
