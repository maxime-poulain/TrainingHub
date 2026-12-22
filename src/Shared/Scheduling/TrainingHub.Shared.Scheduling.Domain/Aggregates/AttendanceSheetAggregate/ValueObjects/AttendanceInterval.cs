using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>A visit may have only an arrival or a departure. A break needs both.</summary>
public sealed class AttendanceInterval : ValueObject
{
    /// <summary>The observed arrival or the start of a break.</summary>
    public DateTimeOffset? From { get; private init; }

    /// <summary>The observed departure or the end of a break.</summary>
    public DateTimeOffset? Until { get; private init; }

    private AttendanceInterval(DateTimeOffset? from, DateTimeOffset? until)
    {
        From = from;
        Until = until;
    }

    /// <summary>Keep observations to the minute without rounding or supplying missing times.</summary>
    public static Result<AttendanceInterval> Create(DateTimeOffset? from, DateTimeOffset? until)
        => (from is null && until is null) || from >= until || !IsMinute(from) || !IsMinute(until)
            ? Result<AttendanceInterval>.Failure(AttendanceSheetErrorCodes.InvalidAttendanceTime,
                "Enter a start or end in whole minutes. The end must follow the start.")
            : Result<AttendanceInterval>.Success(new AttendanceInterval(from?.ToUniversalTime(), until?.ToUniversalTime()));

    internal static bool IsMinute(DateTimeOffset? instant) => instant is null || instant.Value.Ticks % TimeSpan.TicksPerMinute == 0;

    internal int Overlap(AttendanceInterval other)
    {
        var start = From > other.From ? From : other.From;
        var end = Until < other.Until ? Until : other.Until;
        return Math.Max(0, (int)(end!.Value - start!.Value).TotalMinutes);
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return From;
        yield return Until;
    }
}
