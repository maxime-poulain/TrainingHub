using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Accommodations;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;

namespace TrainingHub.DDD.Scheduling.Application.Services.TrainerReplacementServices;

/// <summary>Occurrence-level assignments and invitations.</summary>
public interface ITrainerReplacementApplicationService
{
    /// <summary>List the caller's teaching duties or the administration register.</summary>
    Task<PagedResult<ReplacementSessionDto>> GetAsync(bool administration, PageRequest paging, CancellationToken cancellationToken);

    /// <summary>
    /// Read one page of a session's accommodation requests for the caller's classes, or
    /// <see langword="null"/> for a session they answer for no class of (ADR 0202).
    /// </summary>
    Task<PagedResult<AccommodationRequestDto>?> GetAccommodationRequestsAsync(
        Guid trainingSessionId, bool administration, PageRequest paging, CancellationToken cancellationToken);

    /// <summary>Invite a colleague.</summary>
    Task<Result> ProposeAsync(ReplacementProposalRequest request, bool administration, CancellationToken cancellationToken);

    /// <summary>The trainer teaches a class they had reported they would miss.</summary>
    Task<Result> TakeBackAbsenceAsync(OwnClassRequest request, bool administration, CancellationToken cancellationToken);

    /// <summary>The trainer asks the colleague who agreed to teach a class to give it back.</summary>
    Task<Result> RequestReturnAsync(OwnClassRequest request, CancellationToken cancellationToken);

    /// <summary>The colleague who agreed to teach a class gives it up.</summary>
    Task<Result> GiveUpAsync(OwnClassRequest request, CancellationToken cancellationToken);

    /// <summary>Confirm that a scheduled class cannot take place, before its new date is known.</summary>
    Task<Result> PostponeAsync(PostponeOccurrenceRequest request, bool administration, CancellationToken cancellationToken);

    /// <summary>Call off one class for good while its session goes on.</summary>
    Task<Result> CancelOccurrenceAsync(CancelOccurrenceRequest request, bool administration, CancellationToken cancellationToken);

    /// <summary>Hold one class of a published session in another place.</summary>
    Task<Result> ChangeOccurrenceVenueAsync(ChangeOccurrenceVenueRequest request, bool administration, CancellationToken cancellationToken);

    /// <summary>Give the invited colleague's answer.</summary>
    Task<Result> AnswerAsync(Guid trainingSessionId, Guid invitationId, bool accept, CancellationToken cancellationToken);
}
