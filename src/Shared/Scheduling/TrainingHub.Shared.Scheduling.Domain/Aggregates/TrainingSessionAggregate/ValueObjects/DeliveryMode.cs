using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// How a training session is delivered: in a room, in a remote room, or in both at once.
/// </summary>
/// <remarks>
/// A class rather than a C# <see langword="enum"/>, like <see cref="TrainingSessionStatus"/>
/// beside it.
/// </remarks>
public sealed class DeliveryMode : ValueObject
{
    /// <summary>
    /// Every participant comes to the place.
    /// </summary>
    public static readonly DeliveryMode Onsite = new("Onsite");

    /// <summary>
    /// Every participant joins the remote room.
    /// </summary>
    public static readonly DeliveryMode Remote = new("Remote");

    /// <summary>
    /// The same occurrences are followed from the place and from the remote room, each with a
    /// capacity of its own.
    /// </summary>
    public static readonly DeliveryMode Hybrid = new("Hybrid");

    /// <summary>
    /// The mode's name, as the domain spells it.
    /// </summary>
    public string Name { get; private init; }

    private DeliveryMode(string name)
    {
        Name = name;
    }

    private static readonly DeliveryMode[] All = [Onsite, Remote, Hybrid];

    /// <summary>
    /// Resolves a mode from the name a caller asked for.
    /// </summary>
    /// <remarks>
    /// The counterpart of <see cref="FromName"/> for a name that comes from a request rather than
    /// from a column: a caller can ask for a mode that does not exist, and that is a refusal the
    /// caller is told about, not a corrupted row. The name is matched exactly, as it is stored.
    /// </remarks>
    /// <param name="name">The name asked for.</param>
    /// <returns>The delivery mode, or the refusal of a name the domain does not know.</returns>
    public static Result<DeliveryMode> Create(string name)
    {
        var mode = Array.Find(All, candidate => candidate.Name.Equals(name, StringComparison.Ordinal));

        return mode is null
            ? Result<DeliveryMode>.Failure(TrainingSessionErrorCodes.UnknownDeliveryMode,
                $"'{name}' is not a delivery mode: a session is delivered Onsite, Remote or Hybrid.")
            : Result<DeliveryMode>.Success(mode);
    }

    /// <summary>
    /// Resolves a mode from the exact name stored for it.
    /// </summary>
    /// <remarks>
    /// Throws rather than answering a result: the name comes from the column this type was written
    /// to, so one the domain does not know means the row was changed outside the application, and
    /// no caller can be asked to handle that.
    /// </remarks>
    /// <param name="name">The stored name.</param>
    /// <returns>The delivery mode that name spells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No delivery mode answers to the name.</exception>
    public static DeliveryMode FromName(string name)
        => Array.Find(All, mode => mode.Name.Equals(name, StringComparison.Ordinal))
           ?? throw new ArgumentOutOfRangeException(nameof(name), name, "No delivery mode answers to that name.");

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <summary>
    /// Returns the mode's name.
    /// </summary>
    public override string ToString() => Name;
}
