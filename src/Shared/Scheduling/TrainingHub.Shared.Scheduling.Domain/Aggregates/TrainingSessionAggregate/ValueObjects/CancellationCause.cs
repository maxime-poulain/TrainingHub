using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// Why a session was canceled, one of a closed set.
/// </summary>
/// <remarks>
/// <para>
/// Four causes are the trainer's to choose: <see cref="TrainerUnavailable"/>,
/// <see cref="VenueUnavailable"/>, <see cref="InsufficientDemand"/> and <see cref="Other"/>. The
/// other three are the system's, recorded when the domain cancels a session by itself:
/// <see cref="TrainingWithdrawn"/>, <see cref="TrainerWithdrawn"/> and <see cref="BelowMinimum"/>.
/// A trainer cannot claim one of those.
/// </para>
/// <para>
/// A category rather than a sentence, for the reason a reschedule has one: whatever participants
/// are one day told reads from it, and a category cannot carry a diagnosis. What the trainer wants
/// to add goes into a <see cref="CancellationNote"/>, which stays confidential.
/// </para>
/// </remarks>
public sealed class CancellationCause : ValueObject
{
    /// <summary>The trainer cannot deliver the session: illness or personal reasons.</summary>
    public static readonly CancellationCause TrainerUnavailable = new("TrainerUnavailable", isTheTrainers: true);

    /// <summary>The room, or the remote tool, the session needs is not available.</summary>
    public static readonly CancellationCause VenueUnavailable = new("VenueUnavailable", isTheTrainers: true);

    /// <summary>The trainer cancels ahead of the close, for lack of participants.</summary>
    public static readonly CancellationCause InsufficientDemand = new("InsufficientDemand", isTheTrainers: true);

    /// <summary>Any other reason the trainer has; the note may say which.</summary>
    public static readonly CancellationCause Other = new("Other", isTheTrainers: true);

    /// <summary>The session's training was withdrawn from its trainer, and nobody had joined it.</summary>
    public static readonly CancellationCause TrainingWithdrawn = new("TrainingWithdrawn", isTheTrainers: false);

    /// <summary>The session's trainer was deleted or suspended.</summary>
    public static readonly CancellationCause TrainerWithdrawn = new("TrainerWithdrawn", isTheTrainers: false);

    /// <summary>The session was below its minimum of participants when its enrollment closed.</summary>
    public static readonly CancellationCause BelowMinimum = new("BelowMinimum", isTheTrainers: false);

    /// <summary>
    /// The name of the cause, as it is stored and published.
    /// </summary>
    public string Name { get; private init; }

    /// <summary>
    /// Whether a trainer may cancel for this cause, rather than the system alone.
    /// </summary>
    public bool IsTheTrainers { get; private init; }

    private CancellationCause(string name, bool isTheTrainers)
    {
        Name = name;
        IsTheTrainers = isTheTrainers;
    }

    private static readonly CancellationCause[] All =
    [
        TrainerUnavailable, VenueUnavailable, InsufficientDemand, Other,
        TrainingWithdrawn, TrainerWithdrawn, BelowMinimum,
    ];

    /// <summary>
    /// Reads the cause a trainer chose.
    /// </summary>
    /// <param name="name">The name the trainer sent.</param>
    /// <returns>
    /// The cause, or a refusal when the name is unknown or names a cause only the system records.
    /// </returns>
    public static Result<CancellationCause> ChosenByTheTrainer(string name)
    {
        var cause = Array.Find(All, candidate => candidate.IsTheTrainers && candidate.Name.Equals(name, StringComparison.Ordinal));

        return cause is null
            ? Result<CancellationCause>.Failure(TrainingSessionErrorCodes.UnknownCancellationCause,
                $"'{name}' is not a cause a trainer cancels for: TrainerUnavailable, VenueUnavailable, InsufficientDemand or Other.")
            : Result<CancellationCause>.Success(cause);
    }

    /// <summary>
    /// Returns the cause with the given name, for a value read back from storage.
    /// </summary>
    /// <param name="name">A name this type declares.</param>
    /// <returns>The cause.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No cause answers to that name.</exception>
    public static CancellationCause FromName(string name)
        => Array.Find(All, cause => cause.Name.Equals(name, StringComparison.Ordinal))
           ?? throw new ArgumentOutOfRangeException(nameof(name), name, "No cancellation cause answers to that name.");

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
