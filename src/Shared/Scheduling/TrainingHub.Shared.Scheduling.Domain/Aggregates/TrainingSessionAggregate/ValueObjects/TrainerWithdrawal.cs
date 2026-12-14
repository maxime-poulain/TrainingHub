using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// How the trainer of a session was taken away from it: for good, or for now.
/// </summary>
/// <remarks>
/// The catalog says what happened to the trainer — deleted with their account, or suspended by the
/// administration — and the session cares about one thing only: whether that trainer may ever
/// deliver it again. Either way nobody is left to deliver a published session, so it is canceled
/// whoever enrolled; a draft is thrown away in the first case and kept in the second, for the
/// trainer to publish once reinstated. The counterpart of <see cref="TrainingWithdrawal"/>, for the
/// other half of what a session is given by (ADR 0118).
/// </remarks>
public sealed class TrainerWithdrawal : ValueObject
{
    /// <summary>
    /// The trainer will never deliver anything again: they left the catalog with their account.
    /// </summary>
    public static readonly TrainerWithdrawal Final = new("Final");

    /// <summary>
    /// The trainer may not deliver for now: the administration suspended them, which a
    /// reinstatement can undo.
    /// </summary>
    public static readonly TrainerWithdrawal Reversible = new("Reversible");

    /// <summary>
    /// The withdrawal's name, as the domain spells it.
    /// </summary>
    public string Name { get; private init; }

    private TrainerWithdrawal(string name)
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
