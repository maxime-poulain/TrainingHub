using System.ComponentModel.DataAnnotations;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// The place a training session is delivered at, within
/// <see cref="ChangeTrainingSessionDeliveryHttpRequest"/>.
/// </summary>
/// <remarks>
/// An address is its street, its postal code and its city, so a place sent without one of them is
/// refused here; whether what they say is an address is the domain's to judge.
/// </remarks>
public sealed class TrainingSessionPlaceHttpRequest
{
    /// <summary>What the place is called, if it has a name.</summary>
    public string? VenueName { get; init; }

    /// <summary>The site-wide code of a managed physical room, when one is reserved.</summary>
    public string? RoomCode { get; init; }

    /// <summary>The street of the place, number included.</summary>
    [Required]
    public string Street { get; init; } = null!;

    /// <summary>The postal code of the place.</summary>
    [Required]
    public string PostalCode { get; init; } = null!;

    /// <summary>The city of the place.</summary>
    [Required]
    public string City { get; init; } = null!;

    /// <summary>What a participant needs to know to get into the place.</summary>
    public string? AccessInstructions { get; init; }
}
