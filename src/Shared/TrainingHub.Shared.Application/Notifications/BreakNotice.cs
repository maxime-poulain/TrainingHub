namespace TrainingHub.Shared.Application.Notifications;

/// <summary>A participation break as a notice describes it (ADR 0199).</summary>
/// <param name="Title">The training's title, or <see langword="null"/> when none was found.</param>
/// <param name="MissedClasses">How many classes it covers.</param>
/// <param name="FirstMissedStart">The start of the first one.</param>
/// <param name="ReturnStart">The start of the class the participant comes back for.</param>
public sealed record BreakNotice(string? Title, int MissedClasses, DateTimeOffset FirstMissedStart, DateTimeOffset ReturnStart);
