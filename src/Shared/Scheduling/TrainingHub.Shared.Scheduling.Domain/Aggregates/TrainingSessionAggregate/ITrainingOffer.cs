namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>
/// Answers whether a training is on offer.
/// </summary>
/// <remarks>
/// <para>
/// The rule — a session is published only for a training that is on offer — belongs to
/// <see cref="TrainingSession"/>, while the fact it turns on is held by another bounded context. So
/// the port answers the bare fact and never the decision, the division of labor ADR 0030 draws for
/// a fact the aggregate cannot see: the session asks about its own training, inside
/// <see cref="TrainingSession.PublishAsync"/>, and refuses there.
/// </para>
/// <para>
/// It speaks Scheduling's <see cref="TrainingId"/>. Its adapter forwards the question to the port
/// no context owns, which the Training Catalog answers, because this project may name neither that
/// layer nor the Catalog (ADR 0116, ADR 0119).
/// </para>
/// </remarks>
public interface ITrainingOffer
{
    /// <summary>
    /// Whether the training is on offer: it exists, it is published — neither withdrawn by its
    /// trainer nor withheld by an administrator — and its trainer is not suspended.
    /// </summary>
    /// <param name="trainingId">The training in question.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns><see langword="true"/> when the training is on offer.</returns>
    Task<bool> IsOnOfferAsync(TrainingId trainingId, CancellationToken cancellationToken = default);
}
