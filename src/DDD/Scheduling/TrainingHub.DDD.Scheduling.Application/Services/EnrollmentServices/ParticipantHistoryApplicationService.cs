using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDD.Scheduling.Application.Services.EnrollmentServices;

/// <summary>A trainer’s read of a participant’s history across sessions.</summary>
public interface IParticipantHistoryApplicationService
{
    /// <summary>Finds participants by both names.</summary>
    Task<PagedResult<EnrolledParticipantDto>> SearchParticipantsAsync(
        string firstname, string lastname, PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Lists the participant's visible evaluations and refusals, newest first.</summary>
    Task<PagedResult<ParticipantHistoryEntryDto>> GetParticipantHistoryAsync(
        Guid participantId, PageRequest paging, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
public sealed class ParticipantHistoryApplicationService(
    IParticipantHistoryRepository repository,
    IAccountSearch accounts,
    IAccountNameStore names,
    ITrainerAccountQuery trainers,
    ITrainingTitleQuery trainingTitles,
    TimeProvider timeProvider) : IParticipantHistoryApplicationService
{
    /// <inheritdoc />
    public Task<PagedResult<EnrolledParticipantDto>> SearchParticipantsAsync(
        string firstname, string lastname, PageRequest paging, CancellationToken cancellationToken = default)
        => ParticipantHistoryProjections.SearchAsync(
            firstname, lastname, paging, accounts, timeProvider.GetUtcNow(), repository.FindEnrolledAsync, cancellationToken);

    /// <inheritdoc />
    public Task<PagedResult<ParticipantHistoryEntryDto>> GetParticipantHistoryAsync(
        Guid participantId, PageRequest paging, CancellationToken cancellationToken = default)
        => repository.GetAssessmentsAsync(UserId.Create(participantId), timeProvider.GetUtcNow(), cancellationToken)
            .ToHistoryAsync(participantId, paging, accounts, names, trainers, trainingTitles, cancellationToken);
}
