namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>
/// What a member confirms before taking a seat in a session (ADR 0203).
/// </summary>
public sealed record SessionPrerequisitesDto
{
    /// <summary>The prerequisites the training states now, or <see langword="null"/> when it states none.</summary>
    public string? Text { get; init; }

    /// <summary>What to send back to confirm this exact text, present when there is one.</summary>
    public string? Reference { get; init; }
}
