using TrainingHub.Shared;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Application.Queries;

namespace TrainingHub.DDD.Scheduling.Application.Services.AttendanceServices;

/// <summary>Administrative lookup of recorded attendance across sessions.</summary>
public interface IAttendanceLookupApplicationService
{
    /// <summary>List teaching times open to review on a given day.</summary>
    Task<PagedResult<TeachingTimeDto>> GetTeachingTimesAsync(
        DateOnly day, PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Finds participants by both names.</summary>
    Task<PagedResult<AttendanceParticipantDto>> SearchParticipantsAsync(
        string firstname, string lastname, PageRequest paging, CancellationToken cancellationToken = default);

    /// <summary>Lists one participant's recorded marks, newest first.</summary>
    Task<PagedResult<ParticipantMarkDto>> GetParticipantMarksAsync(
        Guid participantId, PageRequest paging, CancellationToken cancellationToken = default);
}

/// <inheritdoc />
public sealed class AttendanceLookupApplicationService(
    IAttendanceLookupRepository repository,
    IAccountSearch accounts,
    ITrainingTitleQuery trainingTitles,
    TimeProvider timeProvider) : IAttendanceLookupApplicationService
{
    /// <inheritdoc />
    public Task<PagedResult<AttendanceParticipantDto>> SearchParticipantsAsync(
        string firstname, string lastname, PageRequest paging, CancellationToken cancellationToken = default)
        => AttendanceLookupProjections.SearchParticipantsAsync(
            firstname, lastname, paging, accounts, timeProvider.GetUtcNow(), repository.GetRecordedAsync, cancellationToken);

    /// <inheritdoc />
    public Task<PagedResult<ParticipantMarkDto>> GetParticipantMarksAsync(
        Guid participantId, PageRequest paging, CancellationToken cancellationToken = default)
        => repository.GetRecordedAsync([UserId.Create(participantId)], cancellationToken)
            .ToParticipantMarksAsync(paging, participantId, accounts, trainingTitles, timeProvider.GetUtcNow(), cancellationToken);

    /// <inheritdoc />
    public Task<PagedResult<TeachingTimeDto>> GetTeachingTimesAsync(
        DateOnly day, PageRequest paging, CancellationToken cancellationToken = default)
        => repository.GetTeachingAsync(day, cancellationToken)
            .ToTeachingTimesAsync(paging, trainingTitles, cancellationToken);
}
