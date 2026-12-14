namespace TrainingHub.Shared.Application.Queries;

/// <summary>
/// Answers which trainer owns a training, without loading the training.
/// </summary>
/// <remarks>
/// <para>
/// Two askers, one fact. The Catalog's authorization policy that guards every write to a training
/// needs the identifier of its owner, and Scheduling needs the same identifier to make the owner
/// the trainer of a session: a session is delivered by the trainer who owns its training. The
/// question is declared here, where no context is named, because the asking context may not
/// reference the one that knows; the Training Catalog answers it, as the only context that holds
/// it (ADR 0116, ADR 0120).
/// </para>
/// <para>
/// It answers the Catalog's trainer, as a bare <see cref="Guid"/>: each context names a trainer
/// with an identifier type of its own, and this layer may name neither. Not the account behind the
/// trainer: a trainer is a role of the catalog, and every fact the Catalog publishes about one
/// speaks this identifier (ADR 0120).
/// </para>
/// <para>
/// It used to be answered by loading the training through its repository — the training, its
/// title, its description, its prerequisites, its acquired skills and its topics, on the
/// authorization path, before the action that read the very same aggregate a second time. Nothing
/// on either path changes the training, so a projection is the instrument, and a repository would
/// also have put a domain port in the hands of the API layer.
/// </para>
/// </remarks>
public interface ITrainingOwnerQuery
{
    /// <summary>
    /// The identifier of the trainer who owns the training, or <see langword="null"/> when no
    /// training carries that identifier.
    /// </summary>
    /// <remarks>
    /// The null is load-bearing and must not be collapsed into "not the owner". A training that
    /// does not exist satisfies the Catalog's ownership requirement on purpose, so the action can
    /// answer 404 rather than 403 — refusing there would turn "not found" into a lie about
    /// permissions. Scheduling reads it the same way: no training, no session.
    /// </remarks>
    /// <param name="trainingId">
    /// The identifier of the training. A bare <see cref="Guid"/>, for the reason the answer is one.
    /// </param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    Task<Guid?> GetOwnerIdAsync(Guid trainingId, CancellationToken cancellationToken = default);
}
