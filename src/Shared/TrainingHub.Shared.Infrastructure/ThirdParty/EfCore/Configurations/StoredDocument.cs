using System.Text.Json;

namespace TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Configurations;

/// <summary>
/// Writes and reads the JSON a column holds for a value object made of value objects.
/// </summary>
/// <remarks>
/// What is serialized is never a domain type: each mapping declares the storage shape it writes,
/// plain records of text, numbers and moments, and rebuilds the value object from it through the
/// domain's factories (ADR 0115). This type is the one place the format is decided, so every such
/// column is written the same way: property names as declared, and an absent part written as
/// <c>null</c> rather than left out, so a document that lacks a property is one nothing here wrote.
/// </remarks>
public static class StoredDocument
{
    private static readonly JsonSerializerOptions Format = new()
    {
        // A part the storage shape declares and the column does not hold, or holds as a null the
        // shape forbids, fails the read here with the column named, instead of surfacing later as
        // a null nothing expected.
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>
    /// Serializes a storage shape into the text its column holds.
    /// </summary>
    /// <typeparam name="TDocument">The storage shape.</typeparam>
    /// <param name="document">What to write.</param>
    /// <returns>The JSON text.</returns>
    public static string Write<TDocument>(TDocument document)
        where TDocument : notnull
        => JsonSerializer.Serialize(document, Format);

    /// <summary>
    /// Reads a storage shape back from its column, or fails the read naming the column.
    /// </summary>
    /// <typeparam name="TDocument">The storage shape.</typeparam>
    /// <param name="json">The text the column holds.</param>
    /// <param name="column">The column read, named in the failure.</param>
    /// <returns>The storage shape.</returns>
    /// <exception cref="InvalidOperationException">The column does not hold such a document.</exception>
    public static TDocument Read<TDocument>(string json, string column)
        where TDocument : notnull
    {
        try
        {
            return JsonSerializer.Deserialize<TDocument>(json, Format)
                ?? throw new JsonException("The document is null.");
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                $"The stored {column} is not the document this application writes. "
                + "The row was changed outside it.",
                exception);
        }
    }
}
