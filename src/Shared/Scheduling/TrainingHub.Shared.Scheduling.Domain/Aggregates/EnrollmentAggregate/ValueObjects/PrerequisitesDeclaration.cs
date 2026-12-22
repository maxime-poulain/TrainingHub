using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;

/// <summary>
/// What a participant declared about the prerequisites when they took their seat: the text they
/// confirmed and when (ADR 0203).
/// </summary>
/// <remarks>
/// A statement by the participant about themselves. Nobody verifies it and it proves no competence.
/// It keeps the text because the Catalog's own changes afterward, and what was confirmed does not.
/// </remarks>
public sealed class PrerequisitesDeclaration : ValueObject
{
    /// <summary>
    /// The prerequisites as the participant read and confirmed them.
    /// </summary>
    public string Text { get; private init; }

    /// <summary>
    /// When the participant confirmed them, in UTC.
    /// </summary>
    public DateTimeOffset DeclaredAt { get; private init; }

    private PrerequisitesDeclaration(string text, DateTimeOffset declaredAt)
    {
        Text = text;
        DeclaredAt = declaredAt;
    }

    /// <summary>
    /// Builds a <see cref="PrerequisitesDeclaration"/>.
    /// </summary>
    /// <param name="text">The text confirmed, held to the rule of <see cref="StatedPrerequisites"/>.</param>
    /// <param name="declaredAt">When it was confirmed.</param>
    /// <returns>The value, or the rule it broke.</returns>
    public static Result<PrerequisitesDeclaration> Create(string text, DateTimeOffset declaredAt)
        => StatedPrerequisites.Create(text).Match(
            stated => Result<PrerequisitesDeclaration>.Success(
                new PrerequisitesDeclaration(stated.Text, declaredAt.ToUniversalTime())),
            Result<PrerequisitesDeclaration>.Failure);

    /// <inheritdoc />
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Text;
        yield return DeclaredAt;
    }
}
