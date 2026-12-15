using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// Where an enrollment stands: holding a seat, or given up by its participant.
/// </summary>
/// <remarks>
/// A class rather than an <see langword="enum"/>, like <c>TrainingSessionStatus</c>. Two states,
/// because two are all anything can enter yet: waiting for a payment and being canceled with the
/// session arrive with the changes that move an enrollment there (ADR 0127). A withdrawn
/// enrollment is never active again; joining anew is a new enrollment.
/// </remarks>
public sealed class EnrollmentStatus : ValueObject
{
    /// <summary>
    /// The participant holds a seat in the session.
    /// </summary>
    public static readonly EnrollmentStatus Confirmed = new("Confirmed");

    /// <summary>
    /// The participant gave the seat back, before the session began. Final.
    /// </summary>
    public static readonly EnrollmentStatus Withdrawn = new("Withdrawn");

    /// <summary>
    /// The status's name, as the domain spells it.
    /// </summary>
    public string Name { get; private init; }

    private EnrollmentStatus(string name)
    {
        Name = name;
    }

    private static readonly EnrollmentStatus[] All = [Confirmed, Withdrawn];

    /// <summary>
    /// The statuses that hold a seat: an enrollment in one of them counts against the session's
    /// capacity, and a participant has at most one of them per session.
    /// </summary>
    public static IReadOnlyList<EnrollmentStatus> Active { get; } = [Confirmed];

    /// <summary>
    /// Resolves a status from the exact name stored for it.
    /// </summary>
    /// <param name="name">The stored name.</param>
    /// <returns>The status that name spells.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No status answers to the name: the row was changed outside the application.</exception>
    public static EnrollmentStatus FromName(string name)
        => Array.Find(All, status => status.Name.Equals(name, StringComparison.Ordinal))
           ?? throw new ArgumentOutOfRangeException(nameof(name), name, "No enrollment status answers to that name.");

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
