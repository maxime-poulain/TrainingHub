using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// How a training was taken away from the trainer of a session: for good, or for now.
/// </summary>
/// <remarks>
/// The catalog says what happened to the training — deleted, given to a colleague, unpublished by
/// its trainer, withheld by the administration — and the session cares about one thing only:
/// whether its trainer may ever deliver that training again. A draft is thrown away in the first
/// case and kept in the second; a published session behaves the same in both (ADR 0118).
/// </remarks>
public sealed class TrainingWithdrawal : ValueObject
{
    /// <summary>
    /// The trainer will never deliver the training again: it was deleted, or it belongs to
    /// somebody else now.
    /// </summary>
    public static readonly TrainingWithdrawal Final = new("Final");

    /// <summary>
    /// The training is off the offer for now: unpublished by its trainer, or withheld by the
    /// administration. Either can be undone.
    /// </summary>
    public static readonly TrainingWithdrawal Reversible = new("Reversible");

    /// <summary>
    /// The withdrawal's name, as the domain spells it.
    /// </summary>
    public string Name { get; private init; }

    private TrainingWithdrawal(string name)
    {
        Name = name;
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <summary>
    /// Returns the withdrawal's name.
    /// </summary>
    public override string ToString() => Name;
}
