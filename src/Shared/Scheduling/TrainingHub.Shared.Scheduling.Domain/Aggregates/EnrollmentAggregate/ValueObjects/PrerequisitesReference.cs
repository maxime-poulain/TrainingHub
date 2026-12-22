using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using TrainingHub.Shared.Common;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// Which text of the prerequisites a member read, exchanged instead of the text itself (ADR 0203).
/// </summary>
public sealed class PrerequisitesReference : ValueObject
{
    /// <summary>The reference exchanged with the member.</summary>
    public string Value { get; }

    private PrerequisitesReference(string value) => Value = value;

    /// <summary>
    /// Reads what the member sent back. A missing or malformed reference confirms nothing.
    /// </summary>
    /// <param name="value">The reference sent back, if any.</param>
    /// <param name="reference">The reference, or <see langword="null"/> when nothing was confirmed.</param>
    /// <returns>Whether the member confirmed a text.</returns>
    public static bool TryFrom(string? value, [NotNullWhen(true)] out PrerequisitesReference? reference)
    {
        reference = value is { Length: 64 } && value.All(char.IsAsciiHexDigitUpper)
            ? new PrerequisitesReference(value) : null;
        return reference is not null;
    }

    /// <summary>Computes the reference of one exact text.</summary>
    /// <param name="prerequisites">The text the Catalog states.</param>
    /// <returns>The same reference for the same text, and another one for any other.</returns>
    public static PrerequisitesReference For(StatedPrerequisites prerequisites)
    {
        ArgumentNullException.ThrowIfNull(prerequisites);

        return new PrerequisitesReference(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(prerequisites.Text))));
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }
}
