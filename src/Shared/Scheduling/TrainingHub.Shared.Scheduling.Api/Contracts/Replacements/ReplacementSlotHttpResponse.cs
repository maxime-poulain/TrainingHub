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

    /// <summary>Whether this caller teaches the occurrence and can read advance absence reports.</summary>
    public required bool CanViewAbsences { get; init; }

    /// <summary>CanTakeAttendance.</summary>
    public required bool CanTakeAttendance { get; init; }

    /// <summary>InvitationId.</summary>
    public required Guid? InvitationId { get; init; }

    /// <summary>CandidateId.</summary>
    public required Guid? CandidateId { get; init; }

    /// <summary>ProposedStart.</summary>
    public required DateTimeOffset? ProposedStart { get; init; }

    /// <summary>ProposedEnd.</summary>
    public required DateTimeOffset? ProposedEnd { get; init; }

    /// <summary>ExpiresAt.</summary>
    public required DateTimeOffset? ExpiresAt { get; init; }
}
