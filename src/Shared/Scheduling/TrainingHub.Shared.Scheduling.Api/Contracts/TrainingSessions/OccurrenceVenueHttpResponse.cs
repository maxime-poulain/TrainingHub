namespace TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

/// <summary>
/// Where one class is held onsite, as its organizers read it.
/// </summary>
public sealed class OccurrenceVenueHttpResponse
{
    /// <summary>The place.</summary>
    public required TrainingSessionPlaceHttpResponse Place { get; init; }

    /// <summary>The seats of its room.</summary>
    public required int OnsiteCapacity { get; init; }
}
