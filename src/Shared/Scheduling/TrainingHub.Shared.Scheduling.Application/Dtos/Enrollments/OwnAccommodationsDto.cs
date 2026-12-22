namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>
/// The practical needs a participant shares for one session, as they read them back themselves.
/// </summary>
/// <param name="Needs">What they asked for, by name.</param>
/// <param name="ConsentedAt">When they agreed to share it.</param>
public sealed record OwnAccommodationsDto(IReadOnlyList<string> Needs, DateTimeOffset ConsentedAt);
