namespace TrainingHub.Shared.Catalog.Application.Development;

/// <summary>
/// Makes up trainers for a development catalog (ADR 0219).
/// </summary>
public interface IGeneratedTrainerSource
{
    /// <summary>
    /// The fewest trainings a made-up trainer offers.
    /// </summary>
    const int MinimumTrainingsPerTrainer = 1;

    /// <summary>
    /// The most trainings a made-up trainer offers, well under the domain's quota.
    /// </summary>
    const int MaximumTrainingsPerTrainer = 4;

    /// <summary>
    /// Draws new people, different on every call.
    /// </summary>
    /// <param name="trainers">How many of them.</param>
    /// <returns>That many trainers, each offering between one and four trainings.</returns>
    IReadOnlyList<GeneratedTrainer> Draw(int trainers);
}
