using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>A managed physical room has one code across the site, independent of its address.</summary>
public sealed class RoomCode : ValueObject
{
    /// <summary>The longest supported code.</summary>
    public const int MaximumLength = 40;

    /// <summary>The canonical identifier shared by lookups and reservations.</summary>
    public string Value { get; }

    private RoomCode(string value) => Value = value;

    /// <summary>Normalize the code once so differently cased requests reserve the same room.</summary>
    public static Result<RoomCode> Create(string value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaximumLength
            || trimmed.Any(character => !char.IsAsciiLetterOrDigit(character) && character != '-'))
        {
            return Result<RoomCode>.Failure(TrainingSessionErrorCodes.InvalidRoomCode,
                "Use 1 to 40 letters (A–Z), digits or hyphens for the room code.");
        }

        return Result<RoomCode>.Success(new RoomCode(trimmed.ToUpperInvariant()));
    }

    /// <summary>Adjacent classes can share the room. One overlap refuses the whole selection.</summary>
    public static Result CheckAvailability(IEnumerable<OccurrenceSchedule> requested, IReadOnlyList<OccurrenceSchedule> booked)
    {
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(booked);

        return requested.Any(slot => booked.Any(slot.Overlaps))
            ? Result.Failure(TrainingSessionErrorCodes.RoomUnavailable,
                "The room is already booked for at least one of these times.")
            : Result.Success();
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
