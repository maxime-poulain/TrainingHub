namespace TrainingHub.Shared.Application.Queries;

/// <summary>
/// Answers what a training asks its participants to know beforehand, for a context that names a
/// training only by its identifier (ADR 0203).
/// </summary>
/// <remarks>
/// Asked by Scheduling before a member takes a seat, answered by the Training Catalog, which owns
/// the text. It answers the text of the moment; an enrollment keeps the one its participant
/// confirmed.
/// </remarks>
public interface ITrainingPrerequisitesQuery
{
    /// <summary>
    /// Finds the prerequisites a training states now, whether or not it is on offer.
    /// </summary>
    /// <param name="trainingId">The training.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>
    /// The text, in the language its trainer wrote it in, or <see langword="null"/> when the
    /// training states none, as a draft may (ADR 0226), or no longer exists.
    /// </returns>
    Task<string?> FindPrerequisitesAsync(Guid trainingId, CancellationToken cancellationToken = default);
}
