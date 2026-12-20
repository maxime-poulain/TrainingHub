using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;

namespace TrainingHub.DDD.Scheduling.Application.Services.TrainerReplacementServices;

/// <summary>Occurrence-level assignments and invitations.</summary>
public interface ITrainerReplacementApplicationService
{
    /// <summary>List the caller's teaching duties or the administration register.</summary>
    Task<PagedResult<ReplacementSessionDto>> GetAsync(bool administration, PageRequest paging, CancellationToken cancellationToken);

    /// <summary>Invite a colleague.</summary>
    Task<Result> ProposeAsync(ReplacementProposalRequest request, bool administration, CancellationToken cancellationToken);

    /// <summary>Confirm that a scheduled class cannot take place, before its new date is known.</summary>
    Task<Result> PostponeAsync(PostponeOccurrenceRequest request, bool administration, CancellationToken cancellationToken);

    /// <summary>Give the invited colleague's answer.</summary>
    Task<Result> AnswerAsync(Guid trainingSessionId, Guid invitationId, bool accept, CancellationToken cancellationToken);
}
