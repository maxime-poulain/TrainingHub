using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Recorded attendance for one participant or a batch of namesakes.</summary>
public interface IAttendanceLookupRepository
{
    /// <summary>Streams only the requested participants' marks, newest day first.</summary>
    IAsyncEnumerable<RecordedAttendance> GetRecordedAsync(
        IReadOnlyCollection<UserId> participants, CancellationToken cancellationToken);
}

/// <summary>The columns needed to identify a mark and assess whether it can be corrected.</summary>
public sealed class RecordedAttendance
{
    /// <summary>Who held the seat.</summary>
    public required UserId Participant { get; init; }

    /// <summary>Which training's title to ask for.</summary>
    public required TrainingId TrainingId { get; init; }

    /// <summary>The marked day.</summary>
    public required TrainingOccurrenceId TrainingOccurrenceId { get; init; }

    /// <summary>The seat on that day.</summary>
    public required EnrollmentId EnrollmentId { get; init; }

    /// <summary>When the day takes place.</summary>
    public required OccurrenceSchedule Schedule { get; init; }

    /// <summary>What became of the day.</summary>
    public DayOutcome? Outcome { get; init; }

    /// <summary>The current mark alone.</summary>
    public required AttendanceMark Mark { get; init; }
}
