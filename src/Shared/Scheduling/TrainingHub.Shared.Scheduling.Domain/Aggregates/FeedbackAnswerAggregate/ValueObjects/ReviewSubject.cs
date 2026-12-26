using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;

/// <summary>
/// What a review is about: the trainer or the training.
/// </summary>
public sealed class ReviewSubject : ValueObject
{
    /// <summary>The trainer responsible for the session.</summary>
    public static readonly ReviewSubject Trainer = new("Trainer");

    /// <summary>The training the session delivered.</summary>
    public static readonly ReviewSubject Training = new("Training");

    private static readonly ReviewSubject[] All = [Trainer, Training];

    /// <summary>The subject's name, as it is stored and published.</summary>
    public string Name { get; private init; }

    private ReviewSubject(string name)
    {
        Name = name;
    }

    /// <summary>Resolves a subject from the exact name stored for it.</summary>
    /// <param name="name">The stored name.</param>
    /// <returns>The subject that name spells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No subject answers to the name.</exception>
    public static ReviewSubject FromName(string name)
        => Array.Find(All, subject => subject.Name.Equals(name, StringComparison.Ordinal))
           ?? throw new ArgumentOutOfRangeException(nameof(name), name, "No subject of a review answers to that name.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <inheritdoc />
    public override string ToString() => Name;
}
