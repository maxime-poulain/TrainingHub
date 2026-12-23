using System.Collections.Concurrent;
using TrainingHub.Shared.Application.IntegrationEvents;

namespace TrainingHub.Shared.Catalog.Api.TestKit;

/// <summary>
/// The failing neighbor production does not have: a test-only consumer of the trainer-created
/// fact that throws on its first delivery for a marked registration, and succeeds ever after.
/// </summary>
/// <remarks>
/// Registered by <see cref="ApiFactory{TEntryPoint}"/> after the production consumers, so the welcome email
/// has already been delivered when this one throws — which is exactly the interleaving the
/// isolation proof needs: the retry must skip the delivered neighbor and re-run only this
/// consumer (ADR 0034). It acts only on registrations whose first name is <see cref="Marker"/>
/// or <see cref="TimeoutMarker"/> and is a silent no-op for everything else, so every other fact
/// in the suites keeps its first-attempt delivery and its <c>Attempts == 0</c>. A singleton, because the once-only
/// memory must survive the worker's per-message scopes; keyed by contact email so parallel facts
/// and the fixture's lifetime cannot confuse one registration's first delivery with another's.
/// </remarks>
public sealed class FailOnceWhenTrainerCreatedIntegrationEventHandler
    : IIntegrationEventHandler<TrainerCreatedIntegrationEvent>
{
    /// <summary>The first name that opts a registration into one failed delivery.</summary>
    public const string Marker = "Fail-the-first-delivery";

    /// <summary>The first name that opts a registration into one delivery that times out.</summary>
    public const string TimeoutMarker = "Time-out-the-first-delivery";

    private readonly ConcurrentDictionary<string, bool> _alreadyFailed = new();

    /// <inheritdoc />
    public string ConsumerName => "TestKit.FailOnce";

    /// <inheritdoc />
    public Task HandleAsync(TrainerCreatedIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        if (integrationEvent.Firstname is not (Marker or TimeoutMarker)
            || !_alreadyFailed.TryAdd(integrationEvent.ContactEmail, true))
        {
            return Task.CompletedTask;
        }

        var reason = $"{ConsumerName} fails the first delivery for {integrationEvent.ContactEmail}, by design.";

        // What an HTTP client throws when its own deadline passes, while the host keeps running.
        throw integrationEvent.Firstname == TimeoutMarker
            ? new TaskCanceledException(reason, new TimeoutException())
            : new InvalidOperationException(reason);
    }
}
