namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>What one member can do about the waiting list of one session.</summary>
/// <param name="Entry">Their request, or <see langword="null"/> when they have none.</param>
/// <param name="EnrollmentClosed">Whether the session's enrollment has closed, so that no request can be made.</param>
public sealed record WaitingListDto(WaitingEntryDto? Entry, bool EnrollmentClosed);
