using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Dtos.TrainingSessions;

/// <summary>The first date, Brussels times and repetition chosen in Planning.</summary>
public sealed record OccurrencePreviewRequest(DateOnly Day, TimeOnly StartsAt, TimeOnly EndsAt, int Count, string Pattern)
{
    /// <summary>Shows occupied slots without reserving any or disclosing the other sessions.</summary>
    public OccurrencePreviewDto Preview(
        IReadOnlyCollection<CalendarCommitment> commitments,
        IReadOnlyCollection<Unavailability> declarations,
        PostalAddress? address)
    {
        ArgumentNullException.ThrowIfNull(commitments);

        return OccurrenceRepetition.Create(Day, StartsAt, EndsAt, Count, Pattern).Match(
            repetition => new OccurrencePreviewDto
            {
                Occurrences = [.. repetition.Occurrences.Select(item => new OccurrencePreviewItemDto(
                    item.Day, CalendarAvailability.Check(commitments, declarations, item.Schedule, address).Match(() => false, _ => true)))]
            },
            errors => new OccurrencePreviewDto(errors));
    }
}

/// <summary>A proposed selection or the reasons it could not be generated.</summary>
public sealed class OccurrencePreviewDto(IReadOnlyErrorCollection? errors = null)
{
    /// <summary>The proposed local dates, including occupied slots.</summary>
    public IReadOnlyList<OccurrencePreviewItemDto> Occurrences { get; init; } = [];

    /// <summary>Refusals of the repetition or its local times.</summary>
    public IReadOnlyErrorCollection? Errors { get; } = errors;
}

/// <summary>One local date and whether the trainer is already committed.</summary>
public sealed record OccurrencePreviewItemDto(DateOnly Day, bool Occupied);
