using System.Diagnostics.CodeAnalysis;
using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>The member's acceptance of one exact travel warning, by the reference that warning carried.</summary>
public sealed class TravelAcknowledgment : ValueObject
{
    /// <summary>The reference of the warning the member accepted.</summary>
    public string Reference { get; }

    private TravelAcknowledgment(string reference) => Reference = reference;

    /// <summary>
    /// Reads what the member sent back. A blank reference accepts nothing, so the warning is shown again.
    /// </summary>
    /// <param name="reference">The reference sent back, if any.</param>
    /// <param name="acknowledgment">The acceptance, or <see langword="null"/> when nothing was accepted.</param>
    /// <returns>Whether the member accepted a warning.</returns>
    public static bool TryFrom(string? reference, [NotNullWhen(true)] out TravelAcknowledgment? acknowledgment)
    {
        acknowledgment = string.IsNullOrWhiteSpace(reference) ? null : new TravelAcknowledgment(reference);
        return acknowledgment is not null;
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Reference;
    }
}
