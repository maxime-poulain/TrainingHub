namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>
/// One participant of a session, as its trainer reads the list.
/// </summary>
/// <remarks>
/// The name is read from the participant's account when the list is asked for, never stored with
/// the enrollment: it is the account's, current, and absent for an account that stated none
/// (ADR 0126, ADR 0127).
/// </remarks>
public sealed class SessionParticipantDto
{
    /// <summary>The enrollment.</summary>
    public required Guid EnrollmentId { get; init; }

    /// <summary>Whether this enrollment can still be refused at the time of the read.</summary>
    public bool CanRefuse { get; init; }

    /// <summary>The grounds available during the session, for a confirmed participant only.</summary>
    public DisciplineCaseDto? Discipline { get; init; }

    /// <summary>The participant's first name, or <see langword="null"/>.</summary>
    public string? Firstname { get; init; }

    /// <summary>The participant's last name, or <see langword="null"/>.</summary>
    public string? Lastname { get; init; }

    /// <summary>
    /// The kind of seat taken when enrolling, <c>Onsite</c> or <c>Remote</c>: the seat held on every
    /// occurrence that <see cref="ChangedSeats"/> does not name.
    /// </summary>
    public required string Seat { get; init; }

    /// <summary>
    /// The seat held on each occurrence the participant holds another seat for than the one they
    /// enrolled in (ADR 0142). Empty for a participant who follows every occurrence from the same seat.
    /// </summary>
    public IReadOnlyList<ParticipantSeatDto> ChangedSeats { get; init; } = [];

    /// <summary>The occurrences the participant declined after they moved, which they no longer hold a seat for (ADR 0196).</summary>
    public IReadOnlyList<Guid> DeclinedOccurrences { get; init; } = [];

    /// <summary>The occurrences the participant misses by agreement while keeping their seat (ADR 0199).</summary>
    public IReadOnlyList<Guid> OnBreakOccurrences { get; init; } = [];

    /// <summary>The last break they asked for, or null. One they took back is not shown (ADR 0199).</summary>
    public ParticipationBreakDto? ParticipationBreak { get; init; }

    /// <summary>Whether the reader is responsible for the session and may answer the request.</summary>
    public bool CanDecideBreak { get; init; }

    /// <summary>When the participant enrolled.</summary>
    public required DateTimeOffset EnrolledAt { get; init; }
}
