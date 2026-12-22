namespace TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;

/// <summary>The signed-in member's commitments as they stood when the file was taken (CAL-13).</summary>
/// <param name="TakenAt">The instant of the read, in UTC. A later file replaces an earlier one (CAL-15).</param>
/// <param name="Commitments">One entry per occurrence and role, former commitments included.</param>
public sealed record PersonalCalendarExportDto(
    DateTimeOffset TakenAt,
    IReadOnlyList<ExportedCommitmentDto> Commitments);
