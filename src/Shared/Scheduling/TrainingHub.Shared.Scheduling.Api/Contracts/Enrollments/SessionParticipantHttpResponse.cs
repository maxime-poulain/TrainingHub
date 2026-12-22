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

    /// <summary>Whether this enrollment can still be refused at the time of the read.</summary>
    public bool CanRefuse { get; init; }

    /// <summary>The grounds available during the session, for a confirmed participant only.</summary>
    public DisciplineCaseHttpResponse? Discipline { get; init; }

    /// <summary>The participant's first name, or <see langword="null"/> when the account has none.</summary>
    public string? Firstname { get; init; }

    /// <summary>The participant's last name, or <see langword="null"/> when the account has none.</summary>
    public string? Lastname { get; init; }

    /// <summary>
    /// The kind of seat taken when enrolling, <c>Onsite</c> or <c>Remote</c>: the seat held on every
    /// occurrence that <see cref="ChangedSeats"/> does not name.
    /// </summary>
    public required string Seat { get; init; }

    /// <summary>
    /// The seat held on each occurrence the participant holds another seat for than the one they
    /// enrolled in; empty when they follow every day from the same seat (ADR 0142).
    /// </summary>
    public required IReadOnlyList<ParticipantSeatHttpResponse> ChangedSeats { get; init; }

    /// <summary>
    /// The occurrences the participant declined after they moved: they hold no seat for them and
    /// are not expected there. Empty for almost everybody.
    /// </summary>
    public required IReadOnlyList<Guid> DeclinedOccurrences { get; init; }

    /// <summary>The occurrences the participant misses during an approved break. They keep their seat for them.</summary>
    public required IReadOnlyList<Guid> OnBreakOccurrences { get; init; }

    /// <summary>The last break they asked for, or null. One they took back is not shown.</summary>
    public ParticipationBreakHttpResponse? ParticipationBreak { get; init; }

    /// <summary>
    /// Whether the caller is responsible for the session and may answer the request. One that lapsed
    /// can still be refused, and no longer approved.
    /// </summary>
    public bool CanDecideBreak { get; init; }

    /// <summary>When the participant enrolled.</summary>
    public required DateTimeOffset EnrolledAt { get; init; }
}
