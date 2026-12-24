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

    /// <summary>The colleague asked is no longer needed: the trainer teaches the class after all, or a colleague already holds it.</summary>
    public static readonly ReplacementOutcome Withdrawn = new("Withdrawn");

    /// <summary>The trainer took their absence back and teaches the class.</summary>
    public static readonly ReplacementOutcome TakenBack = new("TakenBack");

    /// <summary>The trainer asked their colleague to give the class back.</summary>
    public static readonly ReplacementOutcome ReturnRequested = new("ReturnRequested");

    /// <summary>The colleague gave the class back.</summary>
    public static readonly ReplacementOutcome ReturnAccepted = new("ReturnAccepted");

    /// <summary>The colleague keeps the class.</summary>
    public static readonly ReplacementOutcome ReturnDeclined = new("ReturnDeclined");

    /// <summary>The colleague had not answered at the start, and keeps the class.</summary>
    public static readonly ReplacementOutcome ReturnExpired = new("ReturnExpired");

    /// <summary>The question ended before its answer. The colleague no longer needs to reply.</summary>
    public static readonly ReplacementOutcome ReturnWithdrawn = new("ReturnWithdrawn");

    /// <summary>The class no longer fits the trainer's calendar, and the colleague keeps it.</summary>
    public static readonly ReplacementOutcome ReturnUnavailable = new("ReturnUnavailable");

    /// <summary>The colleague who agreed to teach the class can no longer do so, and said it themselves.</summary>
    public static readonly ReplacementOutcome GivenUp = new("GivenUp");

    /// <summary>Stable name on the wire.</summary>
    public string Name { get; private init; }

    private ReplacementOutcome(string name)
    {
        Name = name;
    }

    private static readonly ReplacementOutcome[] All =
    [
        Pending, Accepted, Declined, Unavailable, Expired, Postponed, Withdrawn, TakenBack,
        ReturnRequested, ReturnAccepted, ReturnDeclined, ReturnExpired, ReturnUnavailable, ReturnWithdrawn,
        GivenUp
    ];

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
