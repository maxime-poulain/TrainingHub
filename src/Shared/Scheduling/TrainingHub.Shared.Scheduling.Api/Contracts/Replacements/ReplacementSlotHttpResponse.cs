using TrainingHub.Shared.Scheduling.Api.Contracts.TrainingSessions;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.Replacements;

/// <summary>Occurrence-level replacement details.</summary>
public sealed class ReplacementSlotHttpResponse
{
    /// <summary>OccurrenceId.</summary>
    public required Guid OccurrenceId { get; init; }

    /// <summary>AssignedTrainerId.</summary>
    public required Guid AssignedTrainerId { get; init; }

    /// <summary>StartsAt.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>EndsAt.</summary>
    public required DateTimeOffset EndsAt { get; init; }

    /// <summary>NeedsReplacement.</summary>
    public required bool NeedsReplacement { get; init; }

    /// <summary>Postponed.</summary>
    public required bool Postponed { get; init; }

    /// <summary>Since when the occurrence awaits a new date, or <see langword="null"/> while it has one.</summary>
    public DateTimeOffset? PostponedAt { get; init; }

    /// <summary>CanPropose.</summary>
    public required bool CanPropose { get; init; }

    /// <summary>Whether this organizer can declare the appointment impossible now.</summary>
    public required bool CanPostpone { get; init; }

    /// <summary>Whether this organizer can call the class off for good while the session goes on.</summary>
    public required bool CanCancel { get; init; }

    /// <summary>Whether this organizer can move the class to another place.</summary>
    public required bool CanChangeVenue { get; init; }

    /// <summary>
    /// Where the class is held onsite, or <see langword="null"/> when it is remote or the caller
    /// neither organizes nor teaches it.
    /// </summary>
    public OccurrenceVenueHttpResponse? Venue { get; init; }

    /// <summary>The seats taken in its room, for the same callers.</summary>
    public required int OnsiteSeatsTaken { get; init; }

    /// <summary>
    /// How many participants asked for accommodations for this class, for the same callers. The
    /// requests themselves have their own endpoint.
    /// </summary>
    public required int AccommodationRequests { get; init; }

    /// <summary>How many of them come to a room that changed after they asked.</summary>
    public required int AccommodationsToCheck { get; init; }

    /// <summary>The places it was moved to, oldest first, for its organizers alone.</summary>
    public required List<VenueChangeHttpResponse> VenueChanges { get; init; }

    /// <summary>Whether this caller teaches the occurrence and can read advance absence reports.</summary>
    public required bool CanViewAbsences { get; init; }

    /// <summary>CanTakeAttendance.</summary>
    public required bool CanTakeAttendance { get; init; }

    /// <summary>Whether this organizer can take back the absence, so the session's trainer teaches the class.</summary>
    public required bool CanTakeBack { get; init; }

    /// <summary>Whether the caller can ask the colleague who teaches their class to give it back.</summary>
    public required bool CanRequestReturn { get; init; }

    /// <summary>
    /// Whether a colleague who agreed holds the class, for its organizers alone. Nobody else is asked to
    /// teach it meanwhile.
    /// </summary>
    public required bool HeldByAColleague { get; init; }

    /// <summary>Whether the caller agreed to teach the class and can still give it up.</summary>
    public required bool CanGiveUp { get; init; }

    /// <summary>
    /// Whether the pending request asks the colleague who teaches the class to give it back. Otherwise
    /// it invites someone to teach.
    /// </summary>
    public required bool AskedBack { get; init; }

    /// <summary>InvitationId.</summary>
    public required Guid? InvitationId { get; init; }

    /// <summary>Whose answer is awaited.</summary>
    public required Guid? CandidateId { get; init; }

    /// <summary>ProposedStart.</summary>
    public required DateTimeOffset? ProposedStart { get; init; }

    /// <summary>ProposedEnd.</summary>
    public required DateTimeOffset? ProposedEnd { get; init; }

    /// <summary>ExpiresAt.</summary>
    public required DateTimeOffset? ExpiresAt { get; init; }
}
