using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Lookup;

/// <summary>Finds participants with recorded attendance by both names.</summary>
public sealed class SearchAttendanceParticipantsQuery : IQuery<PagedResult<AttendanceParticipantDto>>
{
    /// <summary>The participant's first name.</summary>
    public required string Firstname { get; init; }

    /// <summary>The participant's last name.</summary>
    public required string Lastname { get; init; }

    /// <summary>The page of matching participants.</summary>
    public PageRequest Paging { get; init; } = new();
}
