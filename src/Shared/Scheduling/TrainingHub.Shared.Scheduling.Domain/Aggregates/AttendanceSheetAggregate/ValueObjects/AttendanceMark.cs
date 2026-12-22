using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>
/// What a trainer recorded of one participant for one occurrence: present, late or absent, or nothing yet.
/// </summary>
/// <remarks>
/// A mark is the trainer's observation and proves nothing about the occurrence, which the sheet's outcome
/// does (ADR 0145): an absence refunds nothing (ATT-06). Every mark begins <see cref="NotRecorded"/>,
/// and the trainer takes <see cref="Present"/>, <see cref="Late"/> or <see cref="Absent"/>; no one
/// takes <see cref="NotRecorded"/> back.
/// </remarks>
public sealed class AttendanceMark : ValueObject
{
    /// <summary>The time allowed for recording after the current end of an occurrence.</summary>
    public static readonly TimeSpan RecordingPeriod = TimeSpan.FromDays(7);

    /// <summary>Completion leaves the window intact. Interrupted and undelivered occurrences are frozen.</summary>
    public static bool CanRecord(OccurrenceSchedule schedule, OccurrenceOutcome? outcome, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        return outcome?.Kind is null or OccurrenceOutcome.GivenName
            && schedule.StartsAt <= now && now < schedule.EndsAt + RecordingPeriod;
    }

    /// <summary>Administrators can correct delivered occurrences beyond the trainer's deadline.</summary>
    public static bool CanCorrectAsAdministrator(OccurrenceSchedule schedule, OccurrenceOutcome? outcome, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        return schedule.StartsAt <= now && (outcome is null || outcome.SaysTheOccurrenceWasGiven)
            && !ParticipantRetention.AttendanceExpired(schedule.EndsAt, outcome, now);
    }

    /// <summary>
    /// Whether accepting a participant's request may supply the first mark: only once the trainer can no
    /// longer take it, so that a missing mark always has exactly one party able to record it (ADR 0198).
    /// </summary>
    public static bool CanSupplyOnReview(OccurrenceSchedule schedule, OccurrenceOutcome? outcome, DateTimeOffset now)
        => CanCorrectAsAdministrator(schedule, outcome, now) && !CanRecord(schedule, outcome, now);

    /// <summary>Nothing was recorded of the participant yet.</summary>
    public static readonly AttendanceMark NotRecorded = new("NotRecorded");

    /// <summary>The participant was there from the start.</summary>
    public static readonly AttendanceMark Present = new("Present");

    /// <summary>The participant arrived after the start.</summary>
    public static readonly AttendanceMark Late = new("Late");

    /// <summary>The participant did not come.</summary>
    public static readonly AttendanceMark Absent = new("Absent");

    /// <summary>
    /// The mark's name, as it is stored and published.
    /// </summary>
    public string Name { get; private init; }

    private AttendanceMark(string name)
    {
        Name = name;
    }

    private static readonly AttendanceMark[] All = [NotRecorded, Present, Late, Absent];

    /// <summary>
    /// Reads the mark a trainer took.
    /// </summary>
    /// <param name="name">The name the trainer sent.</param>
    /// <returns>The mark, or a refusal when the name is unknown or is <see cref="NotRecorded"/>.</returns>
    public static Result<AttendanceMark> Take(string name)
        => Parse(name).Bind(mark => mark == NotRecorded
            ? Result<AttendanceMark>.Failure(AttendanceSheetErrorCodes.UnknownMark,
                $"'{name}' is not a mark a trainer takes: Present, Late or Absent.")
            : Result<AttendanceMark>.Success(mark));

    /// <summary>
    /// Reads a mark by the exact name it is stored under, <see cref="NotRecorded"/> included.
    /// </summary>
    /// <param name="name">The stored name.</param>
    /// <returns>The mark that name spells, or a refusal when none does.</returns>
    public static Result<AttendanceMark> Parse(string name)
    {
        var mark = Array.Find(All, candidate => candidate.Name.Equals(name, StringComparison.Ordinal));

        return mark is null
            ? Result<AttendanceMark>.Failure(AttendanceSheetErrorCodes.UnknownMark,
                $"'{name}' is not a mark a trainer takes: Present, Late or Absent.")
            : Result<AttendanceMark>.Success(mark);
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <inheritdoc />
    public override string ToString() => Name;
}
