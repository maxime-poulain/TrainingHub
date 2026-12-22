using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;

/// <summary>A change of a make-up that somebody has to hear of (ADR 0200).</summary>
public sealed class MakeUpStep : ValueObject
{
    /// <summary>The participant asked for a make-up.</summary>
    public static readonly MakeUpStep Requested = new("Requested");

    /// <summary>The trainer designated a class.</summary>
    public static readonly MakeUpStep Proposed = new("Proposed");

    /// <summary>The trainer offers no equivalent class.</summary>
    public static readonly MakeUpStep Refused = new("Refused");

    /// <summary>The participant confirmed and holds a place.</summary>
    public static readonly MakeUpStep Booked = new("Booked");

    /// <summary>The participant gave up a proposal or a place.</summary>
    public static readonly MakeUpStep Canceled = new("Canceled");

    /// <summary>The class moved, and the participant has to confirm its new date.</summary>
    public static readonly MakeUpStep Moved = new("Moved");

    /// <summary>The class is no longer available, and the request is open again.</summary>
    public static readonly MakeUpStep Reopened = new("Reopened");

    /// <summary>The published name.</summary>
    public string Name { get; private init; }

    private MakeUpStep(string name)
    {
        Name = name;
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <inheritdoc />
    public override string ToString() => Name;
}
