namespace TrainingHub.Shared.Scheduling.Api.Contracts.Enrollments;

/// <summary>
/// What the caller confirms before taking a seat in a session (ADR 0203).
/// </summary>
public sealed class SessionPrerequisitesHttpResponse
{
    /// <summary>
    /// The prerequisites the training states now, in the language its trainer wrote them in, or
    /// <see langword="null"/> when it states none and nothing is asked.
    /// </summary>
    public string? Text { get; init; }

    /// <summary>What to send back to confirm this exact text, present when there is one.</summary>
    public string? Reference { get; init; }
}
