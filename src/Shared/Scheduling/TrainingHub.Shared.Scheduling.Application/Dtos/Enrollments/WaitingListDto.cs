using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;

/// <summary>What one member can do about the waiting list of one session.</summary>
/// <param name="Entry">Their request, or <see langword="null"/> when they have none.</param>
/// <param name="NoRequestBecause">
/// Why nobody can ask for a seat there now, or <see langword="null"/> when somebody can, and for a draft or an
/// unknown session, about which nothing is said.
/// </param>
public sealed record WaitingListDto(WaitingEntryDto? Entry, Error? NoRequestBecause);
