using TrainingHub.Shared.Common;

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
