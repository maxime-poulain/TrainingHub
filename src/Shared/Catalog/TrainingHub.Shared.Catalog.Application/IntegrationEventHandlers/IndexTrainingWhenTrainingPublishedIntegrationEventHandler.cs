using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Catalog.Application.Search;

namespace TrainingHub.Shared.Catalog.Application.IntegrationEventHandlers;

/// <summary>
/// Puts a draft its trainer publishes into the read-side search index, from the committed fact.
/// </summary>
/// <remarks>
/// The mirror of the removal that a return to a draft triggers, and what makes the pair a lifecycle
/// rather than a one-way door: a trainer who took a training back to a draft puts it in front of the
/// public again without recreating it. Redelivery costs nothing — indexing the same
/// identifiers twice lands on the same entry (ADR 0034).
/// </remarks>
public sealed class IndexTrainingWhenTrainingPublishedIntegrationEventHandler(ITrainingSearchIndexer searchIndexer)
    : IIntegrationEventHandler<TrainingPublishedIntegrationEvent>
{
    /// <inheritdoc />
    public string ConsumerName => "IndexPublishedTraining";

    /// <summary>
    /// Runs the reaction to a delivered fact.
    /// </summary>
    /// <param name="integrationEvent">The fact, deserialized from its envelope.</param>
    /// <param name="cancellationToken">A token to cancel the asynchronous operation.</param>
    public async Task HandleAsync(TrainingPublishedIntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        await searchIndexer.IndexAsync(
            integrationEvent.TrainingId,
            integrationEvent.TrainerId,
            cancellationToken);
}
