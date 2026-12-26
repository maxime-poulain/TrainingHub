namespace TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

/// <summary>
/// What the removal of an answer costs its author, as it was at the decision (ADR 0225).
/// </summary>
/// <param name="ActiveWarnings">How many warnings counted then, this one included when there is one.</param>
/// <param name="WarningEndsAt">
/// When the warning of this removal ends, or <see langword="null"/> when it gave none.
/// </param>
/// <param name="SuspendedUntil">
/// When the suspension this removal started, or met, ends. <see langword="null"/> without one.
/// </param>
public sealed record RemovalCostDto(int ActiveWarnings, DateTimeOffset? WarningEndsAt, DateTimeOffset? SuspendedUntil);
