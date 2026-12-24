using TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

namespace TrainingHub.Shared.Scheduling.Api.Contracts.MakeUps;

/// <summary>A class of another session of the same training.</summary>
public sealed class MakeUpClassHttpResponse
{
    /// <summary>The session that gives the class.</summary>
    public required Guid TrainingSessionId { get; init; }

    /// <summary>The class.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>When it starts. While a new date is awaited, the date it no longer has.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>When it ends, or null once the class is gone or no longer takes place on that date.</summary>
    public required DateTimeOffset? EndsAt { get; init; }

    /// <summary>The delivery mode of its session: <c>Onsite</c>, <c>Remote</c> or <c>Hybrid</c>. It says which seats exist.</summary>
    public required string? Mode { get; init; }

    /// <summary>The city of the room, never its address.</summary>
    public required string? City { get; init; }

    /// <summary>Whether the class was postponed and waits for a new date.</summary>
    public required bool AwaitsNewDate { get; init; }
}

/// <summary>A make-up as its participant reads it, on their enrollment.</summary>
public sealed class MakeUpHttpResponse
{
    /// <summary>The make-up.</summary>
    public required Guid Id { get; init; }

    /// <summary>The missed class of the enrollment's own session.</summary>
    public required Guid MissedOccurrenceId { get; init; }

    /// <summary>
    /// <c>Requested</c>, <c>Proposed</c>, <c>Booked</c>, <c>Refused</c>, <c>Canceled</c>, <c>Missed</c> or <c>Closed</c>.
    /// A proposal that expired reads as requested again. A request older than ninety days, or whose third proposal
    /// expired, reads as closed.
    /// </summary>
    public required string Status { get; init; }

    /// <summary>When the participant asked.</summary>
    public required DateTimeOffset RequestedAt { get; init; }

    /// <summary>The last start a make-up class may have.</summary>
    public required DateTimeOffset ClosesAt { get; init; }

    /// <summary>
    /// When the proposal expires or expired, and null without one. With the status <c>Requested</c>, the proposal was
    /// not confirmed in time and a trainer may propose again.
    /// </summary>
    public required DateTimeOffset? ConfirmBy { get; init; }

    /// <summary>The class wished for, proposed, booked or lost, or null when none is named.</summary>
    public required MakeUpClassHttpResponse? Class { get; init; }

    /// <summary>Whether the class named was lost and the trainer has to designate another one.</summary>
    public required bool Reopened { get; init; }

    /// <summary>The seat held, while the participant answers a proposal or once they confirmed it, and null otherwise.</summary>
    public required string? Seat { get; init; }

    /// <summary>
    /// How many of the three proposals of this absence are left. One that awaits an answer is still among them.
    /// </summary>
    public required int ProposalsLeft { get; init; }

    /// <summary>The way in for that class alone, until it ends, and null otherwise.</summary>
    public required SessionAccessHttpResponse? Access { get; init; }

    /// <summary>Whether the sheet of that class shows the participant attended. The absence stays marked.</summary>
    public required bool Attended { get; init; }

    /// <summary>Whether the participant may still give it up.</summary>
    public required bool CanCancel { get; init; }
}

/// <summary>An absence the participant may ask to make up now.</summary>
public sealed class MakeUpOpportunityHttpResponse
{
    /// <summary>The missed class.</summary>
    public required Guid TrainingOccurrenceId { get; init; }

    /// <summary>When it started.</summary>
    public required DateTimeOffset StartsAt { get; init; }

    /// <summary>The last start a make-up class may have.</summary>
    public required DateTimeOffset ClosesAt { get; init; }
}

/// <summary>A make-up as the trainer of the training reads it. It says nothing of why the class was missed.</summary>
public sealed class MakeUpRequestHttpResponse
{
    /// <summary>The make-up.</summary>
    public required Guid Id { get; init; }

    /// <summary>The training of both classes.</summary>
    public required Guid TrainingId { get; init; }

    /// <summary>What the Catalog calls it.</summary>
    public required string? TrainingTitle { get; init; }

    /// <summary>The participant's first name, or null once their account is gone.</summary>
    public required string? Firstname { get; init; }

    /// <summary>The participant's last name, or null once their account is gone.</summary>
    public required string? Lastname { get; init; }

    /// <summary><c>Requested</c>, <c>Proposed</c> or <c>Booked</c>.</summary>
    public required string Status { get; init; }

    /// <summary>When the missed class started.</summary>
    public required DateTimeOffset MissedStart { get; init; }

    /// <summary>The position of the missed class in its session, counted from one.</summary>
    public required int? MissedNumber { get; init; }

    /// <summary>When the participant asked.</summary>
    public required DateTimeOffset RequestedAt { get; init; }

    /// <summary>The last start a make-up class may have.</summary>
    public required DateTimeOffset ClosesAt { get; init; }

    /// <summary>
    /// When the proposal expires or expired, and null without one. With the status <c>Requested</c>, the proposal was
    /// not confirmed in time and a trainer may propose again.
    /// </summary>
    public required DateTimeOffset? ConfirmBy { get; init; }

    /// <summary>The class wished for, proposed, booked or lost, or null when none is named.</summary>
    public required MakeUpClassHttpResponse? Class { get; init; }

    /// <summary>Whether the class named was lost and another one has to be designated.</summary>
    public required bool Reopened { get; init; }

    /// <summary>The seat held, while the participant answers a proposal or once they confirmed it, and null otherwise.</summary>
    public required string? Seat { get; init; }

    /// <summary>
    /// How many of the three proposals of this absence are left. One that awaits an answer is still among them.
    /// </summary>
    public required int ProposalsLeft { get; init; }
}
