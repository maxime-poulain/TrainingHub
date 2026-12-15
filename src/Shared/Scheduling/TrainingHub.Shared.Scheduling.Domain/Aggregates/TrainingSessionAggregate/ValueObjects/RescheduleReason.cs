using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// Why an occurrence is moved: by a decision taken ahead of time, or because of something nobody
/// could foresee.
/// </summary>
/// <remarks>
/// The category decides which notice applies, and it is all the model keeps: a trainer falling ill
/// is the case the exception was written for, and naming the category <c>Illness</c> would store a
/// fact about somebody's health on every reschedule. What happened, if it is written at all, is
/// written in the confidential <see cref="RescheduleNote"/>.
/// </remarks>
public sealed class RescheduleReason : ValueObject
{
    /// <summary>
    /// The move was decided ahead of time, and it owes the participants forty-eight hours of
    /// notice.
    /// </summary>
    public static readonly RescheduleReason Planned = new("Planned");

    /// <summary>
    /// The trainer cannot deliver the occurrence for a reason nobody could foresee. No notice is
    /// owed, because none can be given.
    /// </summary>
    public static readonly RescheduleReason Unforeseen = new("Unforeseen");

    /// <summary>
    /// The reason's name, as the domain spells it.
    /// </summary>
    public string Name { get; private init; }

    private RescheduleReason(string name)
    {
        Name = name;
    }

    private static readonly RescheduleReason[] All = [Planned, Unforeseen];

    /// <summary>
    /// Reads the reason a person gave for a move.
    /// </summary>
    /// <param name="name">The name that was sent.</param>
    /// <returns>The reason, or a refusal when no reason answers to that name.</returns>
    public static Result<RescheduleReason> Create(string name)
    {
        var reason = Array.Find(All, candidate => candidate.Name.Equals(name, StringComparison.Ordinal));

        return reason is null
            ? Result<RescheduleReason>.Failure(TrainingSessionErrorCodes.UnknownRescheduleReason,
                $"'{name}' is not a reason to reschedule: a move is Planned or Unforeseen.")
            : Result<RescheduleReason>.Success(reason);
    }

    /// <summary>
    /// Resolves a reason from the exact name stored for it.
    /// </summary>
    /// <remarks>
    /// Throws rather than answering a result: the name comes from the column this type was written
    /// to, so one the domain does not know means the row was changed outside the application, and
    /// no caller can be asked to handle that.
    /// </remarks>
    /// <param name="name">The stored name.</param>
    /// <returns>The reschedule reason that name spells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No reschedule reason answers to the name.</exception>
    public static RescheduleReason FromName(string name)
        => Array.Find(All, reason => reason.Name.Equals(name, StringComparison.Ordinal))
           ?? throw new ArgumentOutOfRangeException(nameof(name), name, "No reschedule reason answers to that name.");

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <summary>
    /// Returns the reason's name.
    /// </summary>
    public override string ToString() => Name;
}
