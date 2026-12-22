using System.Security.Cryptography;
using System.Text;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

/// <summary>One member can attend or teach only one class at a time.</summary>
public static class MemberCommitments
{
    /// <summary>Report the first conflicting appointment without naming its session or anyone in it.</summary>
    public static Result Check(IEnumerable<OccurrenceSchedule> requested, IEnumerable<OccurrenceSchedule> commitments)
    {
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(commitments);

        var appointments = commitments.OrderBy(slot => slot.StartsAt).ThenBy(slot => slot.EndsAt).ToArray();
        foreach (var slot in requested.OrderBy(slot => slot.StartsAt))
        {
            var conflict = appointments.FirstOrDefault(slot.Overlaps);
            if (conflict is not null)
            {
                return Result.Failure(TrainingSessionErrorCodes.CommitmentConflict,
                    FormattableString.Invariant($"{conflict.StartsAt:yyyy-MM-ddTHH:mmZ}/{conflict.EndsAt:yyyy-MM-ddTHH:mmZ}"));
            }
        }

        return Result.Success();
    }

    /// <summary>The time to allow between different physical addresses.</summary>
    public const int TravelMinutes = 60;

    /// <summary>Check all overlaps first. Only the exact set of short trips shown can be accepted.</summary>
    public static Result CheckAttendance(
        IEnumerable<OccurrenceSchedule> requested,
        TrainingLocation? destination,
        IReadOnlyList<MemberAppointment> appointments,
        TravelAcknowledgment? travelAcknowledgment = null,
        IEnumerable<OccurrenceSchedule>? otherDates = null,
        byte[]? sessionVersion = null)
    {
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(appointments);
        var days = requested.OrderBy(slot => slot.StartsAt).ToArray();
        return Check(days, appointments.Select(item => item.Schedule))
            .Bind(() => destination is null
                ? Result.Success()
                : CheckTravel(days, destination, appointments, travelAcknowledgment, otherDates ?? [], sessionVersion ?? []));
    }

    private static Result CheckTravel(
        OccurrenceSchedule[] days,
        TrainingLocation destination,
        IReadOnlyList<MemberAppointment> appointments,
        TravelAcknowledgment? acknowledgment,
        IEnumerable<OccurrenceSchedule> otherDates,
        byte[] sessionVersion)
    {
        var trips = new List<string>();
        var itinerary = appointments.Select(item => (item.Schedule, item.Location, Requested: false))
            // The other dates of this session interrupt adjacency. They are remote or at this same venue.
            .Concat(otherDates.Select(day => (Schedule: day, Location: (TrainingLocation?)null, Requested: false)))
            .Concat(days.Select(day => (Schedule: day, Location: (TrainingLocation?)destination, Requested: true)))
            .OrderBy(item => item.Schedule.StartsAt)
            .ThenBy(item => item.Schedule.EndsAt)
            .ToArray();

        for (var index = 1; index < itinerary.Length; index++)
        {
            var (earlier, from, addedEarlier) = itinerary[index - 1];
            var (later, to, addedLater) = itinerary[index];
            if (addedEarlier == addedLater || from is null
                || to is null || from.Address == to.Address)
            {
                continue;
            }

            var end = earlier.EndsAt;
            var start = later.StartsAt;
            var minutes = (start - end).TotalMinutes;
            if (minutes is >= 0 and < TravelMinutes)
            {
                trips.Add(FormattableString.Invariant(
                    $"{Place(from)} {BrusselsTime.Local(end):yyyy-MM-dd HH:mm:ss.FFFFFFF zzz} → {Place(to)} {BrusselsTime.Local(start):yyyy-MM-dd HH:mm:ss.FFFFFFF zzz} · {minutes:0.##}/{TravelMinutes} min"));
            }
        }

        if (trips.Count == 0)
        {
            return Result.Success();
        }

        // Bind the retry to the displayed itinerary. Never put a street or access instructions in a warning.
        var details = string.Join(" • ", trips);
        // Even an unnamed venue can move within one city before the first seat is sold.
        var revision = Convert.ToHexString(sessionVersion);
        var reference = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{revision}:{details}")));
        return acknowledgment?.Reference == reference
            ? Result.Success()
            : Result.Failure(new ErrorCollection
            {
                new Error(TrainingSessionErrorCodes.TravelWarning, details) { Acknowledgment = reference }
            });
    }

    private static string Place(TrainingLocation location) => location.VenueName is { } venue
        ? $"{venue.Value}, {location.Address.City}"
        : location.Address.City;
}
