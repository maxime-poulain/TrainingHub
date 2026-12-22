using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Projections;

/// <summary>
/// The one description of how stated prerequisites become what a member reads, used by both stacks.
/// </summary>
public static class PrerequisitesProjections
{
    /// <summary>
    /// Maps the text a training states, or the absence of one.
    /// </summary>
    /// <param name="prerequisites">The text, or <see langword="null"/> when the training states none.</param>
    /// <returns>The read model.</returns>
    public static SessionPrerequisitesDto ToDto(this StatedPrerequisites? prerequisites)
        => new() { Text = prerequisites?.Text, Reference = prerequisites?.Reference.Value };
}
