using System.Linq.Expressions;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// The one description of how an enrollment becomes its read model, used by both stacks.
/// </summary>
/// <remarks>
/// An expression the CQRS readers hand to the database, compiled once for the layered service —
/// the arrangement <see cref="TrainingSessionProjections"/> already has (ADR 0127).
/// </remarks>
public static class EnrollmentProjections
{
    /// <summary>
    /// The mapping, in the form EF Core can translate.
    /// </summary>
    public static readonly Expression<Func<Enrollment, EnrollmentDto>> ToDtoExpression = enrollment => new EnrollmentDto
    {
        Id = enrollment.Id.Value,
        TrainingSessionId = enrollment.TrainingSessionId.Value,
        Seat = enrollment.Seat.Name,
        AgreedPrice = enrollment.AgreedPrice.ToPriceDto()!,
        EnrolledAt = enrollment.EnrolledAt,
        Status = enrollment.Status.Name,
        WithdrawnAt = enrollment.WithdrawnAt
    };

    private static readonly Func<Enrollment, EnrollmentDto> Compiled = ToDtoExpression.Compile();

    /// <summary>
    /// Maps an enrollment already loaded in memory.
    /// </summary>
    /// <param name="enrollment">The enrollment.</param>
    /// <returns>The read model.</returns>
    public static EnrollmentDto ToDto(this Enrollment enrollment) => Compiled(enrollment);
}
