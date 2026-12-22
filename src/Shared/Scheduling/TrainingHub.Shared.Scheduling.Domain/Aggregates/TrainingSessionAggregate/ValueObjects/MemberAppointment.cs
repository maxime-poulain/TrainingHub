using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>A dated class as the member attends or teaches it, with a place only when onsite.</summary>
public sealed class MemberAppointment : ValueObject
{
    /// <summary>The time reserved.</summary>
    public OccurrenceSchedule Schedule { get; }

    /// <summary>The physical venue, when known.</summary>
    public TrainingLocation? Location { get; }

    private MemberAppointment(OccurrenceSchedule schedule, TrainingLocation? location)
    {
        Schedule = schedule;
        Location = location;
    }

    /// <summary>Combines the schedule and the venue for the effective seat on this date.</summary>
    public static Result<MemberAppointment> Create(OccurrenceSchedule schedule, TrainingLocation? location)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        return Result<MemberAppointment>.Success(new MemberAppointment(schedule, location));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Schedule;
        yield return Location;
    }
}
