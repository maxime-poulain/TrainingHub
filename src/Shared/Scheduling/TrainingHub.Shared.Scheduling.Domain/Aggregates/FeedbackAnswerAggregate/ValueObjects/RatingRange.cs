using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;

/// <summary>
/// How many ratings stand behind a public average, told as a range and never as a number.
/// </summary>
/// <remarks>
/// A reader learns how much an average is worth. An exact number would move with each answer, and next to the
/// average it would give away the stars of the last one (ADR 0223).
/// </remarks>
public sealed class RatingRange : ValueObject
{
    /// <summary>The number of ratings from which the second range begins.</summary>
    public const int Five = 5;

    /// <summary>The number of ratings from which the third range begins.</summary>
    public const int Twenty = 20;

    /// <summary>The number of ratings from which the last range begins.</summary>
    public const int Hundred = 100;

    /// <summary>From one to four ratings.</summary>
    public static readonly RatingRange FewerThanFive = new("FewerThanFive");

    /// <summary>From five to nineteen ratings.</summary>
    public static readonly RatingRange FiveOrMore = new("FiveOrMore");

    /// <summary>From twenty to ninety-nine ratings.</summary>
    public static readonly RatingRange TwentyOrMore = new("TwentyOrMore");

    /// <summary>A hundred ratings or more.</summary>
    public static readonly RatingRange HundredOrMore = new("HundredOrMore");

    /// <summary>The range's name, as the domain spells it.</summary>
    public string Name { get; }

    private RatingRange(string name)
    {
        Name = name;
    }

    /// <summary>Tells which range a number of ratings falls in.</summary>
    /// <param name="ratings">How many ratings were given.</param>
    /// <returns>The range.</returns>
    internal static RatingRange Of(int ratings) => ratings switch
    {
        >= Hundred => HundredOrMore,
        >= Twenty => TwentyOrMore,
        >= Five => FiveOrMore,
        _ => FewerThanFive
    };

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }
}
