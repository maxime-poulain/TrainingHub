using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.TrainingCatalog.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Turns a column read back from the database into the value object it was written from.
/// </summary>
/// <remarks>
/// A converter rebuilds a value object through its factory, so the domain's rules apply to what
/// comes back exactly as they applied to what went in. A row the factory refuses is a row nothing
/// in this application wrote — edited by hand, or written under a rule since tightened — and the
/// read has no honest answer to give for it. The converters used to give <see langword="null"/>,
/// which the nullable annotations promised could not happen, and which surfaced far from here as a
/// <see cref="NullReferenceException"/> on a property the type says is always set. This fails the
/// read instead, naming the column and the rule, which is where the defect is (ADR 0107).
/// <para>
/// A method rather than a lambda inside the converter: a converter is an expression tree, and an
/// expression tree cannot hold a <see langword="throw"/>.
/// </para>
/// </remarks>
public static class StoredValue
{
    /// <summary>
    /// Answers the value the factory built, or fails the read with the factory's refusal.
    /// </summary>
    /// <typeparam name="TValue">The value object the column stores.</typeparam>
    /// <param name="rebuilt">What the value object's factory answered for the stored column.</param>
    /// <param name="column">The column read, named in the failure.</param>
    /// <returns>The rebuilt value object.</returns>
    /// <exception cref="InvalidOperationException">The factory refused the stored value.</exception>
    public static TValue Read<TValue>(Result<TValue> rebuilt, string column)
    {
        ArgumentNullException.ThrowIfNull(rebuilt);

        return rebuilt.Match(
            value => value,
            errors => throw new InvalidOperationException(
                $"The stored {column} is one the domain refuses ({string.Join("; ", errors)}). "
                + "Nothing this application writes can produce it, so the row was changed outside it "
                + "or under a rule that has since been tightened."));
    }
}
