using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// The prerequisites the Catalog states for a training when a member asks for a seat, which the
/// member confirms before taking it (ADR 0203).
/// </summary>
/// <remarks>
/// The text is the Catalog's to write and to change, and it stays in the language its trainer wrote
/// it in. The bound is the one the Catalog holds the text to: the two contexts agree on it today.
/// </remarks>
public sealed class StatedPrerequisites : ValueObject
{
    /// <summary>
    /// The longest a stated text may be.
    /// </summary>
    public const int MaximumLength = 500;

    /// <summary>
    /// The prerequisites, as the Catalog stated them.
    /// </summary>
    public string Text { get; private init; }

    /// <summary>
    /// The reference of this exact text, which a member sends back to say they confirm it.
    /// </summary>
    public PrerequisitesReference Reference => PrerequisitesReference.For(this);

    private StatedPrerequisites(string text)
    {
        Text = text;
    }

    /// <summary>
    /// Builds a <see cref="StatedPrerequisites"/> from the text the Catalog states.
    /// </summary>
    /// <param name="text">The text as stated.</param>
    /// <returns>The value, or the rule it broke.</returns>
    public static Result<StatedPrerequisites> Create(string text)
    {
        var trimmed = text?.Trim();

        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaximumLength)
        {
            return Result<StatedPrerequisites>.Failure(EnrollmentErrorCodes.InvalidPrerequisites,
                $"The prerequisites a member confirms are between 1 and {MaximumLength} characters.");
        }

        return Result<StatedPrerequisites>.Success(new StatedPrerequisites(trimmed));
    }

    /// <summary>
    /// Turns the member's confirmation into the declaration their enrollment keeps.
    /// </summary>
    /// <remarks>
    /// It asks whether the member confirmed this text and never whether they meet it: a declaration
    /// proves no competence, and nobody is refused here for their level.
    /// </remarks>
    /// <param name="confirmed">The reference of the text the member saw and confirmed, if any.</param>
    /// <param name="now">The present instant.</param>
    /// <returns>
    /// The declaration, or a refusal when the member confirmed nothing or confirmed another text.
    /// </returns>
    public Result<PrerequisitesDeclaration> Confirm(PrerequisitesReference? confirmed, DateTimeOffset now)
    {
        if (confirmed is null)
        {
            return Result<PrerequisitesDeclaration>.Failure(EnrollmentErrorCodes.PrerequisitesNotConfirmed,
                "Read the prerequisites of the training and confirm them before taking a seat.");
        }

        return confirmed == Reference
            ? PrerequisitesDeclaration.Create(Text, now)
            : Result<PrerequisitesDeclaration>.Failure(EnrollmentErrorCodes.PrerequisitesChanged,
                "The prerequisites changed since you read them. Read the current text and confirm it.");
    }

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Text;
    }

    /// <summary>
    /// Returns the value as text.
    /// </summary>
    public override string ToString() => Text;
}
