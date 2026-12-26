using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;

/// <summary>
/// Why a comment is reported, one of a closed set.
/// </summary>
/// <remarks>
/// A low rating or an opinion the trainer disputes is no ground, so the set has no "other": whoever reports has
/// to say which of the two it is.
/// </remarks>
public sealed class ReportGround : ValueObject
{
    /// <summary>The comment insults somebody.</summary>
    public static readonly ReportGround Insulting = new("Insulting");

    /// <summary>The comment discriminates against somebody.</summary>
    public static readonly ReportGround Discriminatory = new("Discriminatory");

    private static readonly ReportGround[] All = [Insulting, Discriminatory];

    /// <summary>The ground's name, as it is stored and published.</summary>
    public string Name { get; private init; }

    private ReportGround(string name)
    {
        Name = name;
    }

    /// <summary>Reads the ground somebody chose.</summary>
    /// <param name="name">The name they sent.</param>
    /// <returns>The ground, or a refusal when the name is unknown.</returns>
    public static Result<ReportGround> Choose(string name)
    {
        var ground = Array.Find(All, candidate => candidate.Name.Equals(name, StringComparison.Ordinal));

        return ground is null
            ? Result<ReportGround>.Failure(FeedbackAnswerErrorCodes.UnknownGround,
                "Say whether the comment is insulting or discriminatory. A low rating is no reason to report it.")
            : Result<ReportGround>.Success(ground);
    }

    /// <summary>Resolves a ground from the exact name stored for it.</summary>
    /// <param name="name">The stored name.</param>
    /// <returns>The ground that name spells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No ground answers to the name.</exception>
    public static ReportGround FromName(string name)
        => Array.Find(All, ground => ground.Name.Equals(name, StringComparison.Ordinal))
           ?? throw new ArgumentOutOfRangeException(nameof(name), name, "No ground for a report answers to that name.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <inheritdoc />
    public override string ToString() => Name;
}
