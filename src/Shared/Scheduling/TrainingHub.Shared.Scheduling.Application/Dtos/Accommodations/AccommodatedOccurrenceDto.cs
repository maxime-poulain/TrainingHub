namespace TrainingHub.Shared.Scheduling.Application.Dtos.Accommodations;

/// <summary>
/// One class an accommodation request is for.
/// </summary>
/// <param name="OccurrenceId">The occurrence.</param>
/// <param name="StartsAt">Its start.</param>
/// <param name="EndsAt">Its end.</param>
/// <param name="AwaitsNewDate">Whether it waits for a new date, so the one given no longer holds.</param>
/// <param name="Seat">The seat the participant holds for it, <c>Onsite</c> or <c>Remote</c>.</param>
/// <param name="PlaceChanged">
/// Whether the room they come to changed after they asked, so what was arranged must be checked again.
/// </param>
public sealed record AccommodatedOccurrenceDto(
    Guid OccurrenceId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool AwaitsNewDate, string Seat, bool PlaceChanged);
