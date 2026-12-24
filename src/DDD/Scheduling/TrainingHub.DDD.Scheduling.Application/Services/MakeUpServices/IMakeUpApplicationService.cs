using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;

namespace TrainingHub.DDD.Scheduling.Application.Services.MakeUpServices;

/// <summary>Catching up on one missed class in another session of the same training (ADR 0200).</summary>
public interface IMakeUpApplicationService
{
    /// <summary>Asks to make up a class the caller was marked absent from.</summary>
    /// <param name="request">The missed class, and the class wished for.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>The identifier of the make-up, or why the request was refused.</returns>
    Task<Result<Guid>> CreateRequestAsync(MakeUpRequest request, CancellationToken cancellationToken = default);

    /// <summary>Pages the classes the caller may wish for.</summary>
    /// <param name="enrollmentId">Their enrollment.</param>
    /// <param name="trainingOccurrenceId">The missed class.</param>
    /// <param name="paging">The page.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The classes, soonest first, or <see langword="null"/> when the class is not one of the caller's.</returns>
    Task<PagedResult<MakeUpClassDto>?> GetClassesAsync(
        Guid enrollmentId, Guid trainingOccurrenceId, PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Pages what is open for the trainings the caller gives.</summary>
    /// <param name="paging">The page.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The make-ups, oldest request first.</returns>
    Task<PagedResult<MakeUpRequestDto>> GetRequestsAsync(PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Designates a class of the caller's session.</summary>
    /// <param name="makeUpId">The request.</param>
    /// <param name="host">The class.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the proposal was refused.</returns>
    Task<Result> ProposeAsync(Guid makeUpId, MakeUpClassRequest host, CancellationToken cancellationToken = default);

    /// <summary>Refuses a request for a training the caller gives.</summary>
    /// <param name="makeUpId">The request.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why the refusal was not taken.</returns>
    Task<Result> RefuseAsync(Guid makeUpId, CancellationToken cancellationToken = default);

    /// <summary>Confirms the class proposed to the caller, whose place was held for them.</summary>
    /// <param name="makeUpId">The proposal.</param>
    /// <param name="request">What the caller confirms.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why no place was taken.</returns>
    Task<Result> ConfirmAsync(Guid makeUpId, MakeUpConfirmationRequest request, CancellationToken cancellationToken = default);

    /// <summary>Gives the caller's request, proposal or place up.</summary>
    /// <param name="makeUpId">The make-up.</param>
    /// <param name="cancellationToken">A token to cancel the use case.</param>
    /// <returns>Success, or why it was refused.</returns>
    Task<Result> CancelAsync(Guid makeUpId, CancellationToken cancellationToken = default);
}
