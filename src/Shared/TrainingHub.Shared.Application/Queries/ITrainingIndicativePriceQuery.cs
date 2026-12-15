namespace TrainingHub.Shared.Application.Queries;

/// <summary>
/// Answers what a training usually costs, as its trainer suggests it, for a bounded context that is
/// not the one describing it.
/// </summary>
/// <remarks>
/// <para>
/// The third question asked across contexts, of the same shape as <see cref="ITrainingOwnerQuery"/>
/// and <see cref="ITrainingOfferQuery"/>: one fact, declared here because no context is named here,
/// and answered by the Training Catalog, the only context that holds it (ADR 0116).
/// </para>
/// <para>
/// Scheduling asks it once, when a session is created, and starts the session's own price from the
/// answer; the session keeps its price afterwards, whatever the training goes on to suggest
/// (ADR 0125). The answer is the trainer's suggestion and nothing more: whether it is a price a
/// session may carry is the session's to judge.
/// </para>
/// </remarks>
public interface ITrainingIndicativePriceQuery
{
    /// <summary>
    /// The price the training's trainer suggests, or <see langword="null"/> when they suggest none
    /// or no training answers to the identifier.
    /// </summary>
    /// <param name="trainingId">
    /// The identifier of the training. A bare <see cref="Guid"/>, because each context names a
    /// training with an identifier type of its own and this layer may name neither.
    /// </param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>The suggestion, in plain numbers, or <see langword="null"/>.</returns>
    Task<SuggestedTrainingPrice?> FindIndicativePriceAsync(Guid trainingId, CancellationToken cancellationToken = default);
}

/// <summary>
/// A price a trainer suggests for a training, as it crosses from the Catalog to another context.
/// </summary>
/// <remarks>
/// Plain numbers rather than either context's value object: one context never references another
/// (ADR 0109), and the context that asks judges the numbers with its own rules.
/// </remarks>
/// <param name="AmountExcludingVat">The suggested amount excluding VAT, in euros.</param>
/// <param name="VatRate">The VAT rate, in percent.</param>
public sealed record SuggestedTrainingPrice(decimal AmountExcludingVat, int VatRate);
