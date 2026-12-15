namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>
/// One participant of a session, as its trainer reads the roster.
/// </summary>
/// <remarks>
/// A name and a seat, and nothing that reaches the account: no address, no identifier of it. The
/// name is the account's, read when the roster is; an account erased since has none (ADR 0127).
/// </remarks>
public sealed class SessionParticipantHttpResponse
{
    /// <summary>The enrollment that holds the seat.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>The participant's first name, or <see langword="null"/> when the account has none.</summary>
    public string? Firstname { get; init; }

    /// <summary>The participant's last name, or <see langword="null"/> when the account has none.</summary>
    public string? Lastname { get; init; }

    /// <summary>The kind of seat taken: <c>Onsite</c> or <c>Remote</c>.</summary>
    public required string Seat { get; init; }

    /// <summary>When the participant enrolled.</summary>
    public required DateTimeOffset EnrolledAt { get; init; }
}
