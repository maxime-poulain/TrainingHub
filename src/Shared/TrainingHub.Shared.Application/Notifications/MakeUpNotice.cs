namespace TrainingHub.Shared.Application.Notifications;

/// <summary>One step of a make-up class as a notice describes it (ADR 0200).</summary>
/// <param name="Title">The training's title, or <see langword="null"/> when none was found.</param>
/// <param name="Step">Requested, Proposed, Refused, Booked, Canceled, Moved or Reopened.</param>
/// <param name="MissedStart">When the missed class started.</param>
/// <param name="HostStart">When the class named, or lost, by this step starts.</param>
/// <param name="ConfirmBy">When the proposal expires, for a proposal.</param>
/// <param name="ClosesAt">The last start a make-up class may have.</param>
/// <param name="Seat">The kind of seat held in that class, <c>Onsite</c> or <c>Remote</c>, or <see langword="null"/> when it is not known.</param>
public sealed record MakeUpNotice(
    string? Title, string Step, DateTimeOffset MissedStart, DateTimeOffset? HostStart, DateTimeOffset? ConfirmBy, DateTimeOffset ClosesAt,
    string? Seat = null);
