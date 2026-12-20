namespace TrainingHub.Shared.Application.Notifications;

/// <summary>How the canceled session would have been delivered, without access details.</summary>
/// <param name="Venue">The public name of the physical venue, when known.</param>
/// <param name="Online">Whether the session also offered remote delivery.</param>
public sealed record SessionCancellationDelivery(string? Venue, bool Online);
