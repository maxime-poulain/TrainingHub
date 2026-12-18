using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// Where a training session stands: being prepared, offered for enrollment, called off, or thrown
/// away.
/// </summary>
/// <remarks>
/// A class rather than a C# <see langword="enum"/>: the ubiquitous language names a type, and a
/// field of an enum is not one. There is no <c>Completed</c> here yet: what proves that a session
/// was delivered is decided (ADR 0145) and not built, and a state nothing can enter is not a state.
/// </remarks>
public sealed class TrainingSessionStatus : ValueObject
{
    /// <summary>
    /// The session is being prepared by its trainer. Nobody else sees it and everything about it
    /// may still change. A session is born here.
    /// </summary>
    public static readonly TrainingSessionStatus Draft = new("Draft");

    /// <summary>
    /// The session is offered: it can be enrolled in while its enrollment period is open.
    /// </summary>
    public static readonly TrainingSessionStatus Published = new("Published");

    /// <summary>
    /// The session was called off after it was published. Nothing about it changes anymore.
    /// </summary>
    public static readonly TrainingSessionStatus Canceled = new("Canceled");

    /// <summary>
    /// The session was a draft, and it was thrown away. It is never stored: whoever discarded it
    /// removes it through its repository in the same commit, so no reader ever meets one.
    /// </summary>
    public static readonly TrainingSessionStatus Discarded = new("Discarded");

    /// <summary>
    /// The status's name, as the domain spells it.
    /// </summary>
    public string Name { get; private init; }

    private TrainingSessionStatus(string name)
    {
        Name = name;
    }

    private static readonly TrainingSessionStatus[] All = [Draft, Published, Canceled, Discarded];

    /// <summary>
    /// Resolves a status from the exact name stored for it.
    /// </summary>
    /// <remarks>
    /// Throws rather than answering a result: the name comes from the column this type was written
    /// to, so one the domain does not know means the row was changed outside the application, and
    /// no caller can be asked to handle that.
    /// </remarks>
    /// <param name="name">The stored name.</param>
    /// <returns>The session status that name spells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No session status answers to the name.</exception>
    public static TrainingSessionStatus FromName(string name)
        => Array.Find(All, status => status.Name.Equals(name, StringComparison.Ordinal))
           ?? throw new ArgumentOutOfRangeException(nameof(name), name, "No session status answers to that name.");

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <summary>
    /// Returns the status's name.
    /// </summary>
    public override string ToString() => Name;
}
