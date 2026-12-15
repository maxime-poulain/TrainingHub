using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// Cancellations as the tests ask for them.
/// </summary>
public static class Cancellations
{
    /// <summary>The account of the trainer who cancels in these tests.</summary>
    public static readonly UserId Trainer = UserId.Create(Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7"));

    /// <summary>
    /// A cancellation by the trainer, who is unavailable, at the given instant.
    /// </summary>
    /// <param name="at">The instant the session is canceled, and judged.</param>
    /// <returns>The cancellation.</returns>
    public static SessionCancellation ByTheTrainer(DateTimeOffset at)
        => SessionCancellation.Create(CancellationCause.TrainerUnavailable.Name, Trainer, at).ShouldBeSuccess();
}
