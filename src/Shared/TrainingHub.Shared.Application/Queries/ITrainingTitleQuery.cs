namespace TrainingHub.Shared.Application.Queries;

/// <summary>
/// Answers what some trainings are called, for a context that names a training only by its
/// identifier (ADR 0128).
/// </summary>
/// <remarks>
/// Asked by Scheduling when a member reads their enrollments, answered by the Training Catalog,
/// which owns the title. Read when it is asked and never copied, so a training renamed since is read
/// renamed. One question for a whole page, so a page costs one read whatever its length.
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
}
