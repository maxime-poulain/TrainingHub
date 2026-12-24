using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

namespace TrainingHub.Shared.Scheduling.Application.Dtos.MakeUps;

/// <summary>A class of another session, as somebody making up a missed one reads it (ADR 0200).</summary>
public sealed record MakeUpClassDto
{
    /// <summary>The session that gives the class.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>The class.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>When it starts.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When it ends, or <see langword="null"/> once the class no longer exists.</summary>
    public DateTimeOffset? EndsAt { get; init; }

    /// <summary>The session's delivery mode, which says which seats exist.</summary>
    public string? Mode { get; init; }

    /// <summary>The city of the room, never its address.</summary>
    public string? City { get; init; }

    /// <summary>Whether the class was postponed and waits for a new date.</summary>
    public bool AwaitsNewDate { get; init; }
}

/// <summary>A make-up as its participant reads it beside the absence it answers (ADR 0200).</summary>
public sealed record MakeUpDto
{
    /// <summary>The make-up.</summary>
    public required Guid Id { get; init; }

    /// <summary>The missed class of the enrollment's own session.</summary>
    public required Guid MissedOccurrenceId { get; init; }

    /// <summary>The status at the instant of the reading.</summary>
    public required string Status { get; init; }

    /// <summary>When the participant asked.</summary>
    public required DateTimeOffset RequestedAt { get; init; }

    /// <summary>The last start a make-up class may have.</summary>
    public required DateTimeOffset ClosesAt { get; init; }

    /// <summary>
    /// When the proposal expires or expired. A request that still carries it is a proposal nobody confirmed in time.
    /// </summary>
    public DateTimeOffset? ConfirmBy { get; init; }

    /// <summary>The class wished for, proposed, booked or lost.</summary>
    public MakeUpClassDto? Class { get; init; }

    /// <summary>Whether the class named was lost and the trainer has to designate another one.</summary>
    public bool Reopened { get; init; }

    /// <summary>The seat held, while the participant answers a proposal or once they confirmed it.</summary>
    public string? Seat { get; init; }

    /// <summary>
    /// How many of the three proposals of this absence are left. One that awaits an answer is still among them.
    /// </summary>
    public required int ProposalsLeft { get; init; }

    /// <summary>The way in, for that class alone and until it ends.</summary>
    public SessionAccessDto? Access { get; init; }

    /// <summary>Whether the sheet of that class shows the participant attended.</summary>
    public bool Attended { get; init; }

    /// <summary>Whether the participant may still give it up.</summary>
    public bool CanCancel { get; init; }
}

/// <summary>An absence the participant may ask to make up (ADR 0200).</summary>
/// <param name="TrainingOccurrenceId">The missed class.</param>
/// <param name="StartsAt">When it started.</param>
/// <param name="ClosesAt">The last start a make-up class may have.</param>
public sealed record MakeUpOpportunityDto(Guid TrainingOccurrenceId, DateTimeOffset StartsAt, DateTimeOffset ClosesAt);

/// <summary>A make-up as the trainer of the training reads it (ADR 0200).</summary>
public sealed record MakeUpRequestDto
{
    /// <summary>The make-up.</summary>
    public required Guid Id { get; init; }

    /// <summary>The training of both classes.</summary>
    public required Guid TrainingId { get; init; }

    /// <summary>What the Catalog calls it.</summary>
    public string? TrainingTitle { get; init; }

    /// <summary>The participant's first name, or <see langword="null"/> once their account is gone.</summary>
    public string? Firstname { get; init; }

    /// <summary>The participant's last name, or <see langword="null"/> once their account is gone.</summary>
    public string? Lastname { get; init; }

    /// <summary>The status at the instant of the reading.</summary>
    public required string Status { get; init; }

    /// <summary>When the missed class started.</summary>
    public required DateTimeOffset MissedStart { get; init; }

    /// <summary>The position of the missed class in its session, counted from one.</summary>
    public int? MissedNumber { get; init; }

    /// <summary>When the participant asked.</summary>
    public required DateTimeOffset RequestedAt { get; init; }

    /// <summary>The last start a make-up class may have.</summary>
    public required DateTimeOffset ClosesAt { get; init; }

    /// <summary>
    /// When the proposal expires or expired. A request that still carries it is a proposal nobody confirmed in time.
    /// </summary>
    public DateTimeOffset? ConfirmBy { get; init; }

    /// <summary>The class wished for, proposed, booked or lost.</summary>
    public MakeUpClassDto? Class { get; init; }

    /// <summary>Whether the class named was lost and another one has to be designated.</summary>
    public bool Reopened { get; init; }

    /// <summary>The seat held, while the participant answers a proposal or once they confirmed it.</summary>
    public string? Seat { get; init; }

    /// <summary>
    /// How many of the three proposals of this absence are left. One that awaits an answer is still among them.
    /// </summary>
    public required int ProposalsLeft { get; init; }
}
