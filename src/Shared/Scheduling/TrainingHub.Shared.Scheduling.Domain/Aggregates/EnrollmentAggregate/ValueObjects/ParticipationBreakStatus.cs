using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>Where a participation break stands. The enrollment itself stays confirmed (ADR 0199).</summary>
public sealed class ParticipationBreakStatus : ValueObject
{
    /// <summary>The participant asked, and the trainer has yet to answer. Nothing has changed.</summary>
    public static readonly ParticipationBreakStatus Requested = new("Requested");

    /// <summary>Nobody answered before one of its occurrences began or was called off, so it can no longer be approved.</summary>
    public static readonly ParticipationBreakStatus Lapsed = new("Lapsed");

    /// <summary>The participant took the request back, or it ended with the enrollment.</summary>
    public static readonly ParticipationBreakStatus Retracted = new("Retracted");

    /// <summary>The trainer refused the request.</summary>
    public static readonly ParticipationBreakStatus Refused = new("Refused");

    /// <summary>The trainer approved the break, and at least one of its occurrences is yet to begin.</summary>
    public static readonly ParticipationBreakStatus Approved = new("Approved");

    /// <summary>The break is over: its last occurrence began, the participant returned, or the enrollment ended.</summary>
    public static readonly ParticipationBreakStatus Ended = new("Ended");

    /// <summary>The status's name, as the domain spells it.</summary>
    public string Name { get; private init; }

    /// <summary>Whether it leaves no room for another break: one is asked for, or one is still to be taken.</summary>
    public bool IsOpen => this == Requested || this == Approved;

    private ParticipationBreakStatus(string name) => Name = name;

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }
}
