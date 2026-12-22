namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>
/// Where one occurrence is held onsite, as its organizers read it (ADR 0195).
/// </summary>
/// <param name="Place">The place.</param>
/// <param name="OnsiteCapacity">The seats of its room.</param>
public sealed record OccurrenceVenueDto(TrainingSessionPlaceDto Place, int OnsiteCapacity);

/// <summary>
/// One move of an occurrence to another place, as its organizers review it.
/// </summary>
/// <param name="PreviousVenue">Where it was to be held.</param>
/// <param name="NewVenue">Where it is held instead.</param>
/// <param name="Reason">Why. Confidential.</param>
/// <param name="ChangedAt">When it was confirmed.</param>
/// <param name="ChangedBy">Who confirmed it, when the reader asks for names and the account still has one.</param>
public sealed record VenueChangeDto(
    OccurrenceVenueDto PreviousVenue, OccurrenceVenueDto NewVenue, string Reason, DateTimeOffset ChangedAt, string? ChangedBy);
