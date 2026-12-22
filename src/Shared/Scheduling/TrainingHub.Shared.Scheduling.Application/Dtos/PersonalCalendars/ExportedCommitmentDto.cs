namespace TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;

/// <summary>One occurrence the member attends or teaches, or no longer does.</summary>
/// <remarks>
/// It holds no remote link, place, access instructions or name, so no writer of a calendar file can
/// leak one (CAL-17). A commitment that is over says no seat, mode or city either.
/// </remarks>
/// <param name="TrainingOccurrenceId">The occurrence. A moved occurrence keeps it.</param>
/// <param name="TrainingTitle">The training's title, or null when it is no longer known.</param>
/// <param name="Role"><c>Participant</c> or <c>Trainer</c>.</param>
/// <param name="Standing">One of the constants of this type.</param>
/// <param name="Seat">How the participant attends, or null for a trainer.</param>
/// <param name="Mode">How the session is delivered.</param>
/// <param name="City">The city of an onsite commitment.</param>
/// <param name="IsReplacement">Whether a replacement teaches the occurrence.</param>
/// <param name="StartsAt">The start, or the former start when the commitment is not held.</param>
/// <param name="EndsAt">The end, or the former end when the commitment is not held.</param>
public sealed record ExportedCommitmentDto(
    Guid TrainingOccurrenceId,
    string? TrainingTitle,
    string Role,
    string Standing,
    string? Seat,
    string? Mode,
    string? City,
    bool IsReplacement,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt)
{
    /// <summary>A dated appointment, as "My commitments" shows it.</summary>
    public const string Held = "Held";

    /// <summary>A dated class the participant misses while on break, their seat kept (ADR 0199).</summary>
    public const string OnBreak = "OnBreak";

    /// <summary>Still a commitment, whose former slot is no appointment (ADR 0186).</summary>
    public const string AwaitingNewDate = "AwaitingNewDate";

    /// <summary>The occurrence or its session was canceled.</summary>
    public const string Canceled = "Canceled";

    /// <summary>The occurrence may take place, without this member in this role.</summary>
    public const string GivenUp = "GivenUp";
}
