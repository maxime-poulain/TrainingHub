namespace TrainingHub.Shared.Common.Errors;

/// <summary>
/// Represents an error with a specific error code and error message, and the time when the error occurred.
/// </summary>
public sealed class Error : ValueObject
{
    /// <summary>
    /// Gets the sentence associated with this error, its values kept apart from its words so that
    /// the boundary can say it in another language.
    /// </summary>
    public ErrorSentence Sentence { get; }

    /// <summary>
    /// Gets the error message associated with this error, as its author wrote it.
    /// </summary>
    public string ErrorMessage => Sentence.ToString();

    /// <summary>
    /// Gets the error code associated with this error.
    /// </summary>
    public ErrorCode ErrorCode { get; }

    /// <summary>The zero-based item that failed in a collection, if the refusal concerns a single item.</summary>
    public int? ItemIndex { get; init; }

    /// <summary>The optional reference to echo when accepting this specific warning.</summary>
    public string? Acknowledgment { get; init; }

    /// <summary>
    /// Initializes a new instance of the <see cref="Error"/> class with the specified error code and sentence.
    /// </summary>
    /// <param name="errorCode">The error code associated with this error.</param>
    /// <param name="sentence">The sentence associated with this error.</param>
    public Error(ErrorCode errorCode, ErrorSentence sentence)
    {
        ArgumentNullException.ThrowIfNull(sentence);

        ErrorCode = errorCode;
        Sentence = sentence;
    }

    /// <summary>
    /// Implements value object equality by returning the components that make up this value object.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return ErrorCode;
        yield return ErrorMessage;
        yield return ItemIndex;
        yield return Acknowledgment;
    }

    /// <summary>
    /// Returns a string that represents this error.
    /// </summary>
    public override string ToString()
    {
        return $"{ErrorCode}: {ErrorMessage}";
    }
}
