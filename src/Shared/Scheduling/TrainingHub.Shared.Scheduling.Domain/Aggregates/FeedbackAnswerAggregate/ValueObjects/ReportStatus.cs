using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.FeedbackAnswerAggregate.ValueObjects;

/// <summary>
/// Where the report of a comment stands: waiting for the administration, or decided by it.
/// </summary>
public sealed class ReportStatus : ValueObject
{
    /// <summary>Nobody has decided yet. Visitors still read the comment.</summary>
    public static readonly ReportStatus Pending = new("Pending");

    /// <summary>The administration kept the comment.</summary>
    public static readonly ReportStatus Kept = new("Kept");

    /// <summary>The administration removed the comment, with the answer it belonged to.</summary>
    public static readonly ReportStatus Removed = new("Removed");

    private static readonly ReportStatus[] All = [Pending, Kept, Removed];

    /// <summary>The status's name, as it is stored and published.</summary>
    public string Name { get; private init; }

    private ReportStatus(string name)
    {
        Name = name;
    }

    /// <summary>Every status, in the order of a report's life.</summary>
    /// <returns>The statuses.</returns>
    public static IReadOnlyList<ReportStatus> GetStatuses() => All;

    /// <summary>Reads the decision an administrator took.</summary>
    /// <param name="name">The name they sent.</param>
    /// <returns>Kept or removed, or a refusal: nobody decides to wait.</returns>
    public static Result<ReportStatus> Decide(string name)
    {
        var decision = Array.Find([Kept, Removed], candidate => candidate.Name.Equals(name, StringComparison.Ordinal));

        return decision is null
            ? Result<ReportStatus>.Failure(FeedbackAnswerErrorCodes.UnknownDecision, "Decide to keep the comment or to remove it.")
            : Result<ReportStatus>.Success(decision);
    }

    /// <summary>Resolves a status from the exact name stored for it.</summary>
    /// <param name="name">The stored name.</param>
    /// <returns>The status that name spells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No status answers to the name.</exception>
    public static ReportStatus FromName(string name)
        => Array.Find(All, status => status.Name.Equals(name, StringComparison.Ordinal))
           ?? throw new ArgumentOutOfRangeException(nameof(name), name, "No status of a report answers to that name.");

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Name;
    }

    /// <inheritdoc />
    public override string ToString() => Name;
}
