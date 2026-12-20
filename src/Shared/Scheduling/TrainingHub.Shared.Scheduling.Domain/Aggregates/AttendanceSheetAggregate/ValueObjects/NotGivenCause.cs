using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

/// <summary>
/// Why a trainer says an occurrence was not given, one of a closed set.
/// </summary>
/// <remarks>
/// A category rather than a sentence, for the reason a cancellation's cause is one (ADR 0132): what
/// is owed to the participants reads from it, and a category cannot carry a diagnosis. The set is
/// the trainer's three causes of a cancellation (ADR 0145 named them as the candidates).
/// </remarks>
public sealed class NotGivenCause : ValueObject
{
    /// <summary>The trainer could not deliver the occurrence.</summary>
    public static readonly NotGivenCause TrainerUnavailable = new("TrainerUnavailable");

    /// <summary>The room or online meeting tool was unavailable.</summary>
    public static readonly NotGivenCause VenueUnavailable = new("VenueUnavailable");

    /// <summary>Any other reason the trainer has; the note may say which.</summary>
    public static readonly NotGivenCause Other = new("Other");

    /// <summary>
    /// The cause's name, as it is stored and published.
    /// </summary>
    public string Name { get; private init; }

    private NotGivenCause(string name)
    {
        Name = name;
    }

    private static readonly NotGivenCause[] All = [TrainerUnavailable, VenueUnavailable, Other];

    /// <summary>
    /// Reads the cause a trainer chose.
    /// </summary>
    /// <param name="name">The name the trainer sent.</param>
    /// <returns>The cause, or a refusal when the name is unknown.</returns>
    public static Result<NotGivenCause> Choose(string name)
    {
        var cause = Array.Find(All, candidate => candidate.Name.Equals(name, StringComparison.Ordinal));

        return cause is null
            ? Result<NotGivenCause>.Failure(AttendanceSheetErrorCodes.UnknownCause,
                $"'{name}' is not a cause for an occurrence not given: TrainerUnavailable, VenueUnavailable or Other.")
            : Result<NotGivenCause>.Success(cause);
    }

    /// <summary>
    /// Resolves a cause from the exact name stored for it.
    /// </summary>
    /// <param name="name">The stored name.</param>
    /// <returns>The cause that name spells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No cause answers to the name.</exception>
    public static NotGivenCause FromName(string name)
        => Array.Find(All, cause => cause.Name.Equals(name, StringComparison.Ordinal))
           ?? throw new ArgumentOutOfRangeException(nameof(name), name, "No cause for an occurrence not given answers to that name.");

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <inheritdoc />
    public override string ToString() => Name;
}
