using TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

namespace TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;

/// <summary>Teaching duties visible to this caller.</summary>
public sealed record ReplacementSlotDto(
    Guid OccurrenceId,
    Guid AssignedTrainerId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    bool NeedsReplacement,
    bool Postponed,
    DateTimeOffset? PostponedAt,
    bool CanPropose,
    bool CanPostpone,
    bool CanCancel,
    bool CanChangeVenue,
    bool CanViewAbsences,
    bool CanTakeAttendance,
    Guid? InvitationId,
    Guid? CandidateId,
    DateTimeOffset? ProposedStart,
    DateTimeOffset? ProposedEnd,
    DateTimeOffset? ExpiresAt)
{
    /// <summary>
    /// Where the class is held onsite, or <see langword="null"/> when it is remote or the caller
    /// neither organizes nor teaches it.
    /// </summary>
    public OccurrenceVenueDto? Venue { get; init; }

    /// <summary>The seats taken in its room, for the same callers.</summary>
    public int OnsiteSeatsTaken { get; init; }

    /// <summary>The places it was moved to, oldest first, for its organizers alone (ADR 0195).</summary>
    public IReadOnlyList<VenueChangeDto> VenueChanges { get; init; } = [];
}
