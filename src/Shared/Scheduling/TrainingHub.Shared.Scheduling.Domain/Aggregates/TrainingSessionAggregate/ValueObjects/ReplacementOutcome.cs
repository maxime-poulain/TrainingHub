using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>The facts that participants in a replacement request may need to hear.</summary>
public sealed class ReplacementOutcome : ValueObject
{
    /// <summary>Pending.</summary>
    public static readonly ReplacementOutcome Pending = new("Pending");

    /// <summary>Accepted.</summary>
    public static readonly ReplacementOutcome Accepted = new("Accepted");

    /// <summary>Declined.</summary>
    public static readonly ReplacementOutcome Declined = new("Declined");

    /// <summary>Unavailable.</summary>
    public static readonly ReplacementOutcome Unavailable = new("Unavailable");

    /// <summary>Expired.</summary>
    public static readonly ReplacementOutcome Expired = new("Expired");

    /// <summary>Postponed.</summary>
    public static readonly ReplacementOutcome Postponed = new("Postponed");

    /// <summary>Stable name on the wire.</summary>
    public string Name { get; private init; }

    private ReplacementOutcome(string name)
    {
        Name = name;
    }

    private static readonly ReplacementOutcome[] All = [Pending, Accepted, Declined, Unavailable, Expired, Postponed];

    /// <summary>Reconstitutes a fact from a persisted outcome.</summary>
    public static ReplacementOutcome FromName(string name)
        => Array.Find(All, outcome => outcome.Name.Equals(name, StringComparison.Ordinal))
            ?? throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown replacement outcome.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <inheritdoc />
    public override string ToString() => Name;
}
