using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;

/// <summary>What became of a request to make up a missed class (ADR 0200).</summary>
public sealed class MakeUpStatus : ValueObject
{
    /// <summary>The participant asked, and the trainer has to designate a class.</summary>
    public static readonly MakeUpStatus Requested = new("Requested");

    /// <summary>The trainer designated a class, whose place is held until the participant answers (ADR 0211).</summary>
    public static readonly MakeUpStatus Proposed = new("Proposed");

    /// <summary>The participant holds a place for that one class.</summary>
    public static readonly MakeUpStatus Booked = new("Booked");

    /// <summary>The trainer offers no equivalent class.</summary>
    public static readonly MakeUpStatus Refused = new("Refused");

    /// <summary>The participant gave the request or the place up.</summary>
    public static readonly MakeUpStatus Canceled = new("Canceled");

    /// <summary>The absence was corrected, the enrollment ended, the ninety days passed or the three proposals were used.</summary>
    public static readonly MakeUpStatus Closed = new("Closed");

    /// <summary>The class was given without the participant, who asked again.</summary>
    public static readonly MakeUpStatus Missed = new("Missed");

    private static readonly MakeUpStatus[] All = [Requested, Proposed, Booked, Refused, Canceled, Closed, Missed];

    /// <summary>The stored and published name.</summary>
    public string Name { get; private init; }

    private MakeUpStatus(string name)
    {
        Name = name;
    }

    /// <summary>
    /// Reads the status at an instant. An unanswered proposal goes back to the trainer, and a request
    /// closes with its ninety days, without anything being written.
    /// </summary>
    /// <param name="confirmBy">When the proposal expires, for a proposal.</param>
    /// <param name="closesAt">The end of the ninety days.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>The status everybody reads and every decision starts from.</returns>
    public MakeUpStatus At(DateTimeOffset? confirmBy, DateTimeOffset closesAt, DateTimeOffset now)
    {
        if (this != Requested && (this != Proposed || now < confirmBy))
        {
            return this;
        }

        return now < closesAt ? Requested : Closed;
    }

    /// <summary>Whether nobody answered a proposal in time. Its place is given back by whoever finds it first (ADR 0211).</summary>
    /// <param name="confirmBy">When the proposal expires, that instant excluded.</param>
    /// <param name="now">The present instant.</param>
    /// <returns><see langword="true"/> while the lapsed place has not been given back.</returns>
    public bool HasLapsed(DateTimeOffset? confirmBy, DateTimeOffset now) => this == Proposed && now >= confirmBy;

    /// <summary>Finds a status by its stored name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The status.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No status answers to that name.</exception>
    public static MakeUpStatus FromName(string name)
        => Array.Find(All, status => status.Name.Equals(name, StringComparison.Ordinal))
           ?? throw new ArgumentOutOfRangeException(nameof(name), name, "No make-up status answers to that name.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <inheritdoc />
    public override string ToString() => Name;
}
