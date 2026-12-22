using TrainingHub.Shared.Api.Contracts.Errors;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Translations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using TrainingHub.Shared.Api.Contracts.Mappings;

namespace TrainingHub.Shared.Api.Http;

/// <summary>
/// Turns a failed <c>Result</c> into the one error body this API publishes.
/// </summary>
/// <remarks>
/// Every failure leaves through here, so the shape is decided once. It used to be decided at each
/// of the forty places a controller returned one, which is how the API ended up serving four
/// different error shapes depending on where a request failed.
/// <para>
/// The body is a <see cref="ProblemDetails"/>, RFC 7807, because that is already what
/// <c>[ApiController]</c> produces on its own for a malformed body or a bare <c>NotFound()</c> —
/// so publishing anything else meant disagreeing with the framework inside the same API.
/// </para>
/// <para>
/// The domain codes are not lost to the standard: the <c>domainErrors</c> extension carries the same
/// <see cref="ErrorHttpResponse"/> array as before, unchanged down to the nested code. A client
/// branching on <c>DuplicateTitle</c> keeps its logic and changes only where it reads it from.
/// </para>
/// </remarks>
public static class ProblemResultExtensions
{
    /// <summary>
    /// Builds the problem body for a business failure, at the status code the caller decides.
    /// </summary>
    /// <remarks>
    /// The status code stays the controller's call. Whether a duplicate title is a 409 and a
    /// version mismatch a 412 is a protocol decision, and this helper deliberately does not make
    /// it — it only guarantees that whatever the answer, the body looks the same.
    /// </remarks>
    /// <param name="controller">The controller answering the request.</param>
    /// <param name="statusCode">The status code this failure maps to.</param>
    /// <param name="errors">The failure as the application layer reported it.</param>
    public static ActionResult Problem(
        this ControllerBase controller,
        int statusCode,
        IEnumerable<Error> errors)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(errors);

        return controller.Problem(statusCode, errors.ToHttp());
    }

    /// <summary>
    /// Builds the problem body from errors already expressed in the API's own vocabulary.
    /// </summary>
    /// <remarks>
    /// The overload exists for the few places that have no <c>Result</c> to start from — a
    /// missing <c>If-Match</c> header, for one, which is a failure the application layer never
    /// hears about.
    /// </remarks>
    public static ActionResult Problem(
        this ControllerBase controller,
        int statusCode,
        IReadOnlyList<ErrorHttpResponse> errors)
    {
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(errors);

        var problem = CreateProblem(controller.HttpContext, statusCode, errors);

        // ObjectResult with the media type stated, not StatusCode(int, object). That overload
        // produces a bare ObjectResult with no ContentTypes, so content negotiation lands on the
        // JSON formatter's first media type — application/json. The framework's own error paths
        // (a bare NotFound(), model-state validation, the exception handlers) all send
        // application/problem+json, so business failures were the one family of errors answering
        // with a different content type than every other failure in the same API. ADR 0004 claims
        // the opposite in its consequences; this is the line that makes the claim true.
        return new ObjectResult(problem)
        {
            StatusCode = statusCode,
            ContentTypes = { "application/problem+json" }
        };
    }

    internal static ProblemDetails CreateProblem(
        HttpContext context,
        int statusCode,
        IReadOnlyList<ErrorHttpResponse> errors)
    {
        var translatedErrors = Translate(context, errors);

        var problem = new ProblemDetails
        {
            Status = statusCode,
            // The first message is the summary; the whole set stays available below. Picking one
            // for `detail` beats leaving it null, which is what a caller reads first.
            Detail = translatedErrors.Count > 0 ? translatedErrors[0].ErrorMessage : null,
            Instance = context.Request.Path
        };

        problem.Extensions[DomainErrorsExtension] = translatedErrors;
        return problem;
    }

    /// <summary>
    /// Answers each refusal in the request's language, where the catalog knows its code.
    /// </summary>
    /// <remarks>
    /// The one translation point of the API, seated in the sink both overloads flow through
    /// (ADR 0089). Each entry is looked up by its code in the domain error catalog against the
    /// culture the localization middleware resolved: a hit answers that language's sentence, a
    /// miss keeps the sentence the layer authored — which covers the codes whose messages
    /// interpolate runtime values, the codes several sentences share, and everything the catalog
    /// has not learned yet. A resource with a placeholder wraps the invariant detail supplied by
    /// the application, such as a conflicting time interval. The codes themselves never move: a client branching on them keeps its logic in
    /// every language.
    /// </remarks>
    private static List<ErrorHttpResponse> Translate(
        HttpContext context,
        IReadOnlyList<ErrorHttpResponse> errors)
    {
        // The BCL's own GetService rather than the container package's helper, because outside an
        // .Extensions namespace this layer may not depend on that package at all
        // (OnlyTheCompositionRoot_RegistersServices) — and a host that never registered
        // localization keeps the authored sentences rather than throwing on its first refusal.
        if (context.RequestServices
                .GetService(typeof(IStringLocalizer<DomainErrorResources>))
            is not IStringLocalizer<DomainErrorResources> localizer)
        {
            return [.. errors];
        }

        return [.. errors.Select(error =>
        {
            var sentence = localizer[error.ErrorCode, error.ErrorMessage];

            return sentence.ResourceNotFound
                ? error
                : new ErrorHttpResponse { ErrorCode = error.ErrorCode, ErrorMessage = sentence.Value, ItemIndex = error.ItemIndex, Acknowledgment = error.Acknowledgment };
        })];
    }

    /// <summary>
    /// The member carrying this API's own error codes on a problem document.
    /// </summary>
    /// <remarks>
    /// Not <c>errors</c>, which is the name RFC 7807's own <c>ValidationProblemDetails</c> uses for
    /// a map of field name to messages. The two shapes were arriving under one name:
    /// <c>PUT /Trainer/me</c> with a malformed email answered <c>errors: {"ContactEmail": [...]}</c>
    /// on one host and <c>errors: [{errorCode, errorMessage}]</c> on the other, so a client that
    /// deserialized <c>errors</c> worked against one host and threw against the other.
    /// <para>
    /// Renaming the domain half is the cheaper of the two fixes and the more honest one: the field
    /// map is the standard's meaning of <c>errors</c>, and these codes are ours.
    /// </para>
    /// <para>
    /// That request now answers <c>domainErrors</c> on both hosts: the CQRS validation behavior
    /// returns a failed <c>Result</c> rather than throwing, so a rejected command leaves through
    /// here like every other business failure. What still publishes the field map is what the
    /// standard means by it — the data annotations on the request contracts, Identity's rejections,
    /// and the query validators, which have no <c>Result</c> to fail into.
    /// </para>
    /// </remarks>
    public const string DomainErrorsExtension = "domainErrors";
}
