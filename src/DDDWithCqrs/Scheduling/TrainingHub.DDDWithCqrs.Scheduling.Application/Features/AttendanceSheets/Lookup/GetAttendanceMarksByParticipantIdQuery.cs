using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Lookup;

/// <summary>Lists the current marks for one participant across all their enrollments.</summary>
public sealed class GetAttendanceMarksByParticipantIdQuery : IQuery<PagedResult<ParticipantMarkDto>>
{
    /// <summary>The participant's account.</summary>
    public Guid ParticipantId { get; init; }

    /// <summary>The page of recorded marks.</summary>
    public PageRequest Paging { get; init; } = new();
}
