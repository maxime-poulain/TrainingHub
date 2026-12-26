namespace TrainingHub.Shared.Scheduling.Application.Dtos.CommentReports;

/// <summary>
/// What a search for the author of a removed comment answers, to the administrator who made it and to nobody else.
/// It is the one read model that names an author (ADR 0222).
/// </summary>
/// <param name="MemberId">The account that wrote the comment.</param>
public sealed record FoundAuthorDto(Guid MemberId);
