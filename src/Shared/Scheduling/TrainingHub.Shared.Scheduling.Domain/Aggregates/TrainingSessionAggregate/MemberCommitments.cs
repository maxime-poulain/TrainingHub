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

    /// <summary>Report every conflicting date of a selection at its position, as ADR 0177 asks.</summary>
    /// <remarks>A date that could not be read keeps its position and conflicts with nothing.</remarks>
    public static Result CheckSelection(
        IReadOnlyList<Result<OccurrenceSchedule>> requested, IReadOnlyList<OccurrenceSchedule> commitments)
    {
        ArgumentNullException.ThrowIfNull(requested);

        var errors = new ErrorCollection();
        for (var index = 0; index < requested.Count; index++)
        {
            var conflictResult = requested[index].Match(slot => Check([slot], commitments), _ => Result.Success());
            conflictResult.Switch(() => { }, failures => errors.AddErrors(failures.Select(error =>
                new Error(error.ErrorCode, error.ErrorMessage) { ItemIndex = index })));
        }

        return errors.ToResult();
    }

    /// <summary>The time to allow between different physical addresses.</summary>
    public const int TravelMinutes = 60;

    /// <summary>
    /// Whether too little time separates two consecutive commitments held at different addresses. An
    /// overlap is not a trip, and a remote class is held nowhere.
    /// </summary>
    public static bool IsShortTrip(
        (OccurrenceSchedule Schedule, TrainingLocation? Location) earlier,
        (OccurrenceSchedule Schedule, TrainingLocation? Location) later)
        => earlier.Location is not null && later.Location is not null
            && earlier.Location.Address != later.Location.Address
            && (later.Schedule.StartsAt - earlier.Schedule.EndsAt).TotalMinutes is >= 0 and < TravelMinutes;

    /// <summary>Check all overlaps first. Only the exact set of short trips shown can be accepted.</summary>
    public static Result CheckAttendance(
        IEnumerable<(OccurrenceSchedule Schedule, TrainingLocation? Location)> requested,
        IReadOnlyList<MemberAppointment> appointments,
        TravelAcknowledgment? travelAcknowledgment = null,
        IEnumerable<(OccurrenceSchedule Schedule, TrainingLocation? Location)>? otherDates = null,
        byte[]? sessionVersion = null)
    {
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(appointments);
        var days = requested.ToArray();
        return Check(days.Select(day => day.Schedule), appointments.Select(item => item.Schedule))
            .Bind(() => CheckTravel(days, appointments, travelAcknowledgment, otherDates ?? [], sessionVersion ?? []));
    }

    private static Result CheckTravel(
        (OccurrenceSchedule Schedule, TrainingLocation? Location)[] days,
        IReadOnlyList<MemberAppointment> appointments,
        TravelAcknowledgment? acknowledgment,
        IEnumerable<(OccurrenceSchedule Schedule, TrainingLocation? Location)> otherDates,
        byte[] sessionVersion)
    {
        var trips = new List<string>();
        var itinerary = appointments.Select(item => (item.Schedule, item.Location, Requested: false))
            // The other dates of this session interrupt adjacency, each where it is held (ADR 0195).
            .Concat(otherDates.Select(day => (day.Schedule, day.Location, Requested: false)))
            .Concat(days.Select(day => (day.Schedule, day.Location, Requested: true)))
            .OrderBy(item => item.Schedule.StartsAt)
            .ThenBy(item => item.Schedule.EndsAt)
            .ToArray();

        for (var index = 1; index < itinerary.Length; index++)
        {
            var (earlier, from, addedEarlier) = itinerary[index - 1];
            var (later, to, addedLater) = itinerary[index];
            if (addedEarlier != addedLater && from is not null && to is not null
                && IsShortTrip((earlier, from), (later, to)))
            {
                var end = earlier.EndsAt;
                var start = later.StartsAt;
                var minutes = (start - end).TotalMinutes;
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
