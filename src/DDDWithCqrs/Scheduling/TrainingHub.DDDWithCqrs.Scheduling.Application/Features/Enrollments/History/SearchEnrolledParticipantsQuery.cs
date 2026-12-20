using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.History;

/// <summary>Finds participants with a retained enrollment by both names.</summary>
public sealed class SearchEnrolledParticipantsQuery : IQuery<PagedResult<EnrolledParticipantDto>>
{
    /// <summary>The participant's first name.</summary>
    public required string Firstname { get; init; }

    /// <summary>The participant's last name.</summary>
    public required string Lastname { get; init; }

    /// <summary>The page of matching participants.</summary>
    public PageRequest Paging { get; init; } = new();
}
