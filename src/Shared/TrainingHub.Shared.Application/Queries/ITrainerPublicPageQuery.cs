namespace TrainingHub.Shared.Application.Queries;

/// <summary>
/// Answers which trainers have a public page, for a bounded context that is not the one publishing it.
/// </summary>
/// <remarks>
/// <para>
/// One more question of the shape ADR 0116 gives: a fact, declared here because no context is named
/// here, and answered by the Training Catalog. A participant a trainer refused is given the way to
/// write to that trainer, which is their public page. It is Scheduling that tells them, and the page
/// is the Catalog's (ADR 0208). Scheduling asks it too before it answers a visitor what participants think of
/// that trainer, so that those reviews leave with the page (ADR 0223).
/// </para>
/// <para>
/// A trainer has a public page while something of theirs is on offer (ADR 0070). The answer is the
/// one the page itself gives a visitor, read where the page reads it, so a link built on it leads
/// where the page says it does. It is a different question from <see cref="ITrainingOfferQuery"/>,
/// which reads the Catalog's write model for a decision committed at once.
/// </para>
/// </remarks>
public interface ITrainerPublicPageQuery
{
    /// <summary>
    /// Which of some trainers have a public page anybody can open now.
    /// </summary>
    /// <param name="trainerIds">
    /// The identifiers of the trainers. Bare <see cref="Guid"/> values, because each context names a
    /// trainer with an identifier type of its own and this layer may name neither.
    /// </param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>
    /// The identifiers of the trainers who have one; a trainer with nothing on offer, a suspended
    /// one, and one who no longer exists are absent alike.
    /// </returns>
    Task<IReadOnlySet<Guid>> FindWithPublicPageAsync(
        IReadOnlyCollection<Guid> trainerIds,
        CancellationToken cancellationToken = default);
}
