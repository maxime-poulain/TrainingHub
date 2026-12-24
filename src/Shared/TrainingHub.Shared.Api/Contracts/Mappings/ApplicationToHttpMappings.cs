using TrainingHub.Shared.Api.Contracts.Errors;
using TrainingHub.Shared.Api.Contracts.Outbox;
using TrainingHub.Shared.Application.Dtos.Outbox;
using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Api.Contracts.Mappings;

/// <summary>
/// Translates what the shared application layer answers into what the API publishes: the outbox's
/// operator surface, and the errors every call may report.
/// </summary>
/// <remarks>
/// One translation for both hosts, for the same reason the projections of
/// <c>Shared.Catalog.Application</c> are shared: two hosts advertised as serving the same REST API cannot
/// be allowed to describe the same trainer differently.
/// <para>
/// The direction of the dependency is the one the layering asks for — the API knows the
/// application layer, never the reverse. What changes is that the knowledge now stops here,
/// in a handful of methods, instead of running through every action signature and every
/// <c>[ProducesResponseType]</c>.
/// </para>
/// </remarks>
public static class ApplicationToHttpMappings
{
    /// <summary>
    /// Publishes one message the outbox gave up on (ADR 0061).
    /// </summary>
    public static PoisonedMessageHttpResponse ToHttp(this PoisonedMessageDto message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return new PoisonedMessageHttpResponse
        {
            Id = message.Id,
            Name = message.Name,
            Version = message.Version,
            OccurredOnUtc = message.OccurredOnUtc,
            Attempts = message.Attempts,
            Error = message.Error,
            RequeuedOnUtc = message.RequeuedOnUtc,
            DeliveredConsumers = message.DeliveredConsumers
        };
    }

    /// <summary>
    /// Publishes a page of them.
    /// </summary>
    public static List<PoisonedMessageHttpResponse> ToHttp(
        this IEnumerable<PoisonedMessageDto> messages) => [.. messages.Select(ToHttp)];

    /// <summary>
    /// Publishes one error an application call reported, in the words the caller reads.
    /// </summary>
    /// <param name="error">The error.</param>
    /// <param name="sentence">Its sentence, in the language of the request.</param>
    /// <returns>The error, in the API's own vocabulary.</returns>
    public static ErrorHttpResponse ToHttp(this Error error, string sentence)
    {
        ArgumentNullException.ThrowIfNull(error);

        return new ErrorHttpResponse
        {
            ErrorMessage = sentence,
            ItemIndex = error.ItemIndex,
            Acknowledgment = error.Acknowledgment,
            ErrorCode = error.ErrorCode.Value
        };
    }
}
