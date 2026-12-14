namespace TrainingHub.Shared.Application.Queries;

/// <summary>
/// Answers which account owns a training, for a bounded context that is not the one describing it.
/// </summary>
/// <remarks>
/// A context that plans or sells a training has to know that the training exists and whose it is,
/// and it may not reference the context that knows: one bounded context never references another
/// (ADR 0109). So the question is declared here, where no context is named, and answered by the
/// Training Catalog, the only context that holds the answer (ADR 0116).
/// <para>
/// It answers an account rather than a trainer on purpose. <c>TrainerId</c> is the Catalog's own
/// identifier and means nothing outside it, while <see cref="UserId"/> is the kernel's and names
/// the same person in every context (ADR 0112).
/// </para>
/// <para>
/// A published language this small is kept small deliberately: one fact, read when a use case
/// needs it, and nothing about what the training contains. A consumer that needs a second fact
/// asks a second question, so that no context ends up reading the whole of another through a
/// port that grew.
/// </para>
/// </remarks>
public interface ITrainingOwnerAccountQuery
{
    /// <summary>
    /// The account of the trainer who owns the training, or <see langword="null"/> when no
    /// training carries that identifier.
    /// </summary>
    /// <param name="trainingId">
    /// The identifier of the training. A bare <see cref="Guid"/>, because each context names a
    /// training with an identifier type of its own and this layer may name neither.
    /// </param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    Task<UserId?> GetOwnerAccountIdAsync(Guid trainingId, CancellationToken cancellationToken = default);
}
