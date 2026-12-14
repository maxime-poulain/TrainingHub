using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>
/// Scheduling's answer to <see cref="ITrainingOffer"/>: the question passed on, in the words of
/// the layer no context owns, to the context that knows.
/// </summary>
/// <remarks>
/// The session asks in Scheduling's language, with its own <see cref="TrainingId"/>, because the
/// domain may name nothing outside its context (ADR 0030); the Catalog answers in the language of
/// <see cref="ITrainingOfferQuery"/>, because it may not name Scheduling (ADR 0116). This adapter
/// is the one place the two meet, and it translates an identifier and nothing else: whether the
/// session may be published stays the session's decision (ADR 0119).
/// </remarks>
/// <param name="trainingOfferQuery">The Catalog's answer, through the port no context owns.</param>
public sealed class TrainingOffer(ITrainingOfferQuery trainingOfferQuery) : ITrainingOffer
{
    /// <inheritdoc />
    public Task<bool> IsOnOfferAsync(TrainingId trainingId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trainingId);

        return trainingOfferQuery.IsOnOfferAsync(trainingId.Value, cancellationToken);
    }
}
