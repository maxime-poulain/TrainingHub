using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.GetById;

/// <summary>
/// Reads one enrollment, and only if the caller is its participant.
/// </summary>
/// <param name="id">The enrollment.</param>
public sealed class GetEnrollmentByIdQuery(Guid id) : IQuery<EnrollmentDto?>
{
    /// <summary>The enrollment.</summary>
    public Guid Id { get; } = id;
}
