using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

/// <summary>
/// How the remote part of a session is joined: the address of the remote room and what to know
/// before opening it.
/// </summary>
/// <remarks>
/// The address is an absolute HTTPS one. It is handed to every remote participant, and a link
/// that travels in clear, or one that only means something on the trainer's own machine, is not
/// one the product can hand out.
/// </remarks>
public sealed class RemoteAccess : ValueObject
{
    /// <summary>
    /// The longest the address of a remote room may be.
    /// </summary>
    public const int UrlMaximumLength = 2048;

    /// <summary>
    /// The address of the remote room.
    /// </summary>
    public Uri Url { get; private init; }

    /// <summary>
    /// What to know before joining, or <see langword="null"/> when nothing needs saying.
    /// </summary>
    public AccessInstructions? Instructions { get; private init; }

    private RemoteAccess(Uri url, AccessInstructions? instructions)
    {
        Url = url;
        Instructions = instructions;
    }

    /// <summary>
    /// Builds a <see cref="RemoteAccess"/> from raw input.
    /// </summary>
    /// <param name="url">The address of the remote room, as written.</param>
    /// <param name="instructions">What to know before joining, if anything needs saying.</param>
    /// <returns>The value, or the rule it broke.</returns>
    public static Result<RemoteAccess> Create(string url, AccessInstructions? instructions = null)
    {
        var trimmed = url?.Trim() ?? string.Empty;

        if (trimmed.Length > UrlMaximumLength
            || !Uri.TryCreate(trimmed, UriKind.Absolute, out var parsed)
            || parsed.Scheme != Uri.UriSchemeHttps)
        {
            return Result<RemoteAccess>.Failure(TrainingSessionErrorCodes.InvalidRemoteAccessUrl,
                $"The address of a remote room is an absolute HTTPS address of at most {UrlMaximumLength} characters.");
        }

        return Result<RemoteAccess>.Success(new RemoteAccess(parsed, instructions));
    }

    /// <summary>
    /// Yields the parts this value is compared by.
    /// </summary>
    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Url;
        yield return Instructions;
    }
}
