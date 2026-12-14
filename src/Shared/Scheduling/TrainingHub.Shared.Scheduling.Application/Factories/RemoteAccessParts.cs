namespace TrainingHub.Shared.Scheduling.Application.Factories;

/// <summary>
/// The parts of a remote room, as a trainer fills them in, before the domain judges them.
/// </summary>
/// <remarks>
/// What <see cref="DeliveryConfigurationFactory"/> builds a
/// <see cref="Domain.Aggregates.TrainingSessionAggregate.ValueObjects.RemoteAccess"/> from, present
/// exactly when a remote room was sent.
/// </remarks>
public sealed class RemoteAccessParts
{
    /// <summary>
    /// The address of the remote room, an absolute HTTPS address.
    /// </summary>
    public required string Url { get; init; }

    /// <summary>
    /// What a participant needs to know before opening the remote room, if anything.
    /// </summary>
    public string? Instructions { get; init; }
}
