using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>One revision of the evidence for a participant, including the breaks observed during that class.</summary>
public sealed class AttendanceTime : ValueObject
{
    /// <summary>Schedule at the time of recording, retained across moves.</summary>
    public OccurrenceSchedule Schedule { get; private init; }

    /// <summary>Visits in chronological order.</summary>
    public IReadOnlyList<AttendanceInterval> Visits { get; private init; }

    /// <summary>Null means unknown. An empty list confirms there were no breaks.</summary>
    public IReadOnlyList<AttendanceInterval>? Breaks { get; private init; }

    /// <summary>When instruction actually ended, if known.</summary>
    public DateTimeOffset? ActualEnd { get; private init; }

    /// <summary>Account responsible for this revision.</summary>
    public UserId Author { get; private init; }

    /// <summary>When the evidence was recorded.</summary>
    public DateTimeOffset RecordedAt { get; private init; }

    /// <summary>Confidential and present only for an administrative correction.</summary>
    public AttendanceCorrectionReason? Reason { get; private init; }

    private AttendanceTime(OccurrenceSchedule schedule, AttendanceInterval[] visits, AttendanceInterval[]? breaks,
        DateTimeOffset? actualEnd, UserId author, DateTimeOffset now, AttendanceCorrectionReason? reason)
    {
        Schedule = schedule;
        Visits = Array.AsReadOnly(visits);
        Breaks = breaks is null ? null : Array.AsReadOnly(breaks);
        ActualEnd = actualEnd?.ToUniversalTime();
        Author = author;
        RecordedAt = now.ToUniversalTime();
        Reason = reason;
    }

    /// <summary>Count only the intersection of each break with time present. A gap counts once.</summary>
    public int? Minutes => ActualEnd is null || Breaks is null || Visits.Count == 0
                           || Visits.Any(visit => visit.From is null || visit.Until is null)
        ? null
        : Visits.Sum(visit => visit.Overlap(visit) - Breaks.Sum(visit.Overlap));

    /// <summary>Validate both timelines against the schedule and what could already have been observed.</summary>
    public static Result<AttendanceTime> Create(OccurrenceSchedule schedule, IReadOnlyList<AttendanceInterval> visits,
        IReadOnlyList<AttendanceInterval>? breaks, DateTimeOffset? actualEnd, UserId author, DateTimeOffset now,
        AttendanceCorrectionReason? reason = null)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(visits);
        ArgumentNullException.ThrowIfNull(author);

        var limit = actualEnd ?? (now < schedule.EndsAt ? now : schedule.EndsAt);
        if (!AttendanceInterval.IsMinute(actualEnd) || actualEnd <= schedule.StartsAt
            || actualEnd > schedule.EndsAt || actualEnd > now
            || !Fits(visits, schedule.StartsAt, limit, true)
            || (breaks is not null && !Fits(breaks, schedule.StartsAt, limit, false)))
        {
            return Result<AttendanceTime>.Failure(AttendanceSheetErrorCodes.InvalidAttendanceTime,
                "Enter observed times in whole minutes, within the occurrence and in order, without overlaps or incomplete breaks.");
        }

        return Result<AttendanceTime>.Success(new AttendanceTime(schedule, [.. visits], breaks?.ToArray(),
            actualEnd, author, now, reason));
    }

    private static bool Fits(IReadOnlyList<AttendanceInterval> intervals, DateTimeOffset start, DateTimeOffset end,
        bool allowMissing)
    {
        // Only the first arrival and last departure may be open. Interior gaps need two distinct observations.
        for (var index = 0; index < intervals.Count; index++)
        {
            var interval = intervals[index];
            if (interval is null || (interval.From is null && (!allowMissing || index != 0))
                || (interval.Until is null && (!allowMissing || index != intervals.Count - 1))
                || interval.From < start || interval.From > end || interval.Until < start || interval.Until > end)
            {
                return false;
            }

            start = interval.Until ?? end;
        }

        return true;
    }

    internal bool SameEvidence(AttendanceTime other)
        => Schedule == other.Schedule && ActualEnd == other.ActualEnd && Visits.SequenceEqual(other.Visits)
           && (Breaks is null ? other.Breaks is null : other.Breaks is not null && Breaks.SequenceEqual(other.Breaks));

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Schedule;
        yield return ActualEnd;
        yield return Author;
        yield return RecordedAt;
        yield return Reason;
        yield return Visits.Count;
        foreach (var visit in Visits)
        {
            yield return visit;
        }

        yield return Breaks?.Count;
        foreach (var pause in Breaks ?? [])
        {
            yield return pause;
        }
    }
}
