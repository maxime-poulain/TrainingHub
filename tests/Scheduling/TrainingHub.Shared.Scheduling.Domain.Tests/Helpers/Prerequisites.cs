using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// The prerequisites a training states, as the tests write them.
/// </summary>
public static class Prerequisites
{
    /// <summary>The prerequisites of that text.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The value.</returns>
    public static StatedPrerequisites Of(string text) => StatedPrerequisites.Create(text).ShouldBeSuccess();
}
