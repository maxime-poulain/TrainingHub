namespace TrainingHub.Shared.Application.Queries;

/// <summary>
/// Answers what some trainings are called, for a context that names a training only by its
/// identifier (ADR 0128).
/// </summary>
/// <remarks>
/// Scheduling records the title when a member enrolls. Current visibility controls moderation
/// and navigation independently of that historical wording.
/// </remarks>
public interface ITrainingTitleQuery
{
    /// <summary>
    /// Finds the titles of some trainings, whatever has become of them since.
    /// </summary>
    /// <param name="trainingIds">The trainings.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>
    /// Each training's title by its identifier; a training that no longer exists is absent.
    /// </returns>
    Task<IReadOnlyDictionary<Guid, string>> FindTitlesAsync(
        IReadOnlyCollection<Guid> trainingIds,
        CancellationToken cancellationToken = default);

    /// <summary>Returns the current visibility of each existing training in one batch.</summary>
    Task<IReadOnlyDictionary<Guid, TrainingVisibility>> FindVisibilityAsync(
        IReadOnlyCollection<Guid> trainingIds,
        CancellationToken cancellationToken = default);
}

/// <summary>Whether a public link is available and whether moderation hides a historical title.</summary>
public sealed record TrainingVisibility(bool OnOffer, bool Withheld);
