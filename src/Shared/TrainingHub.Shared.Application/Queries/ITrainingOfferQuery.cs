namespace TrainingHub.Shared.Application.Queries;

/// <summary>
/// Answers whether a training is on offer, for a bounded context that is not the one describing it.
/// </summary>
/// <remarks>
/// <para>
/// The second question asked across contexts, of the same shape as
/// <see cref="ITrainingOwnerQuery"/>: one fact, declared here because no context is named
/// here, and answered by the Training Catalog, the only context that holds it (ADR 0116). A session
/// is offered for enrollment only while its training is, and it is Scheduling that refuses; this
/// port says nothing about sessions.
/// </para>
/// <para>
/// It answers the fact the Catalog's own write model holds now — the training is published and its
/// trainer is not suspended — rather than what its search index has learned so far, because a
/// decision taken on it is committed at once (ADR 0119).
/// </para>
/// </remarks>
public interface ITrainingOfferQuery
{
    /// <summary>
    /// Whether the training is on offer: it exists, it is published — neither withdrawn by its
    /// trainer nor withheld by an administrator — and its trainer is not suspended.
    /// </summary>
    /// <param name="trainingId">
    /// The identifier of the training. A bare <see cref="Guid"/>, because each context names a
    /// training with an identifier type of its own and this layer may name neither.
    /// </param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns><see langword="true"/> when the training is on offer.</returns>
    Task<bool> IsOnOfferAsync(Guid trainingId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Which of some trainings are on offer: the same fact as <see cref="IsOnOfferAsync"/>, asked
    /// once for a page that names several trainings, so that the page costs one read whatever its
    /// length (ADR 0185).
    /// </summary>
    /// <param name="trainingIds">The identifiers of the trainings.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>
    /// The identifiers of the trainings on offer; one that is not, or that no longer exists, is
    /// absent.
    /// </returns>
    Task<IReadOnlySet<Guid>> FindOnOfferAsync(
        IReadOnlyCollection<Guid> trainingIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Which of some trainings the administration withholds: the one thing a participant is told
    /// about a training that left the offer (ADR 0187). It says that a training is withheld and
    /// nothing more: the reason the administration wrote is its owner's to read (ADR 0052), and
    /// no question here carries it.
    /// </summary>
    /// <param name="trainingIds">The identifiers of the trainings.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>
    /// The identifiers of the withheld trainings; one that is not withheld, or that no longer
    /// exists, is absent.
    /// </returns>
    Task<IReadOnlySet<Guid>> FindWithheldAsync(
        IReadOnlyCollection<Guid> trainingIds,
        CancellationToken cancellationToken = default);
}
