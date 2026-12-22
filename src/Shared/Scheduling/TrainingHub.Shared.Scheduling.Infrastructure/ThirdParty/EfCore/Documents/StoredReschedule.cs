using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore.Documents;

/// <summary>
/// The storage shape of an <see cref="OccurrenceReschedule"/> inside a document: the history of an
/// occurrence, whether the session still holds it or called it off.
/// </summary>
internal sealed record StoredReschedule(
    StoredSchedule PreviousSchedule,
    StoredSchedule NewSchedule,
    string Reason,
    Guid RescheduledBy,
    DateTimeOffset RescheduledAt,
    string? Note,
    DateTimeOffset? PostponedAt = null)
{
    /// <summary>
    /// Takes the storage shape of a move.
    /// </summary>
    public static StoredReschedule From(OccurrenceReschedule reschedule) => new(
        StoredSchedule.From(reschedule.PreviousSchedule),
        StoredSchedule.From(reschedule.NewSchedule),
        reschedule.Reason.Name,
        reschedule.RescheduledBy.Value,
        reschedule.RescheduledAt,
        reschedule.Note?.Value,
        reschedule.PostponedAt);

    /// <summary>
    /// What the move's factory answers for these parts, each read under the column's name.
    /// </summary>
    public Result<OccurrenceReschedule> ToReschedule(string column) => OccurrenceReschedule.Create(
        PreviousSchedule.ToSchedule(column),
        NewSchedule.ToSchedule(column),
        RescheduleReason.FromName(Reason),
        UserId.Create(RescheduledBy),
        RescheduledAt,
        Note is null ? null : StoredValue.Read(RescheduleNote.Create(Note), column),
        PostponedAt);
}
