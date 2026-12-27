using System.Text.Json;
using TrainingHub.GeneratedClients;

namespace TrainingHub.Blazor.Client.Tests.Infrastructure;

/// <summary>
/// The exceptions a generated client throws, built once for every page test.
/// </summary>
/// <remarks>
/// Five test files used to declare their own, in three different argument styles, and the shapes
/// had already drifted. The wire truth these encode: a status declared with a
/// <c>ProblemDetails</c> body arrives as <see cref="ApiException{TResult}"/>, its extensions —
/// <c>errors</c> for a validation refusal, <c>domainErrors</c> for a business one — as
/// <see cref="JsonElement"/> in the extension data; anything else arrives as the bare
/// <see cref="ApiException"/> whose <c>Message</c> is the generator's own sentence.
/// </remarks>
internal static class ApiExceptions
{
    /// <summary>The room refusal names no competing trainer, session or participant.</summary>
    internal const string RoomUnavailable = "The room is already booked for at least one of these times.";

    /// <summary>What an organizer reads when a colleague already teaches a class of their selection.</summary>
    internal const string ClassHeldByAColleague = "A colleague already agreed to teach at least one of the selected classes.";

    /// <summary>Every part a training may lack, in the words and the order of the domain.</summary>
    internal static readonly string[] EverythingATrainingMayLack =
    [
        "A published training needs a description.",
        "A published training needs prerequisites.",
        "A published training needs acquired skills.",
        "A published training needs at least one topic."
    ];

    /// <summary>The refusal to publish an unfinished training, with one error per missing part.</summary>
    public static ApiException<ProblemDetails> TrainingIncomplete()
    {
        var exception = Refused(400, EverythingATrainingMayLack[0]);
        exception.Result.AdditionalProperties["domainErrors"] = JsonSerializer.SerializeToElement(
            EverythingATrainingMayLack.Select(sentence => new { errorCode = "Training.Incomplete", errorMessage = sentence }));
        return exception;
    }

    /// <summary>The 409 of a title another training of the same trainer already carries.</summary>
    /// <param name="sentence">The sentence in the reader's language.</param>
    public static ApiException<ProblemDetails> DuplicateTitle(string sentence) =>
        Named(409, "Training.DuplicateTitle", sentence);

    /// <summary>A private trip that can be acknowledged by its current reference.</summary>
    public static ApiException<ProblemDetails> TravelWarning(string reference)
    {
        var exception = Refused(400, "Charleroi → Brussels · 15/60 min");
        exception.Result.AdditionalProperties["domainErrors"] = JsonSerializer.SerializeToElement(new[]
        {
            new { errorCode = "TrainingSession.TravelWarning", acknowledgment = reference, errorMessage = exception.Result.Detail }
        });
        return exception;
    }

    /// <summary>A refusal whose problem document leads with one sentence.</summary>
    /// <param name="statusCode">The status the API answered.</param>
    /// <param name="detail">The document's <c>detail</c>.</param>
    public static ApiException<ProblemDetails> Refused(int statusCode, string detail) => new(
        "refused",
        statusCode,
        response: null,
        new Dictionary<string, IEnumerable<string>>(),
        new ProblemDetails { Detail = detail },
        innerException: null);

    /// <summary>A business refusal carrying its domain errors, the way the API writes them.</summary>
    /// <param name="statusCode">The status the API answered.</param>
    /// <param name="messages">The <c>errorMessage</c> of each domain error, in order.</param>
    public static ApiException<ProblemDetails> RefusedWithDomainErrors(
        int statusCode,
        params string[] messages)
    {
        var problem = new ProblemDetails { Detail = messages.FirstOrDefault() };

        problem.AdditionalProperties["domainErrors"] = JsonSerializer.SerializeToElement(
            messages.Select(message => new { errorCode = "Test.Refused", errorMessage = message }));

        return new ApiException<ProblemDetails>(
            "refused",
            statusCode,
            response: null,
            new Dictionary<string, IEnumerable<string>>(),
            problem,
            innerException: null);
    }

    /// <summary>The refusal of a class at the hours of another one, with the interval the API writes in UTC.</summary>
    /// <param name="sentence">The sentence in the reader's language.</param>
    public static ApiException<ProblemDetails> CommitmentConflict(string sentence) =>
        Named(400, "TrainingSession.CommitmentConflict", sentence);

    /// <summary>The 404 of a member without a request once no request can be made.</summary>
    public static ApiException<ProblemDetails> EnrollmentClosed() =>
        Named(404, "TrainingSession.EnrollmentClosed", "Enrollment has closed.");

    /// <summary>The 404 of a member without a request before any request can be made.</summary>
    public static ApiException<ProblemDetails> EnrollmentNotOpen() =>
        Named(404, "TrainingSession.EnrollmentNotOpen", "Enrollment has not opened yet.");

    /// <summary>The refusal of an answer while its author is suspended.</summary>
    public static ApiException<ProblemDetails> FeedbackSuspended() =>
        Named(400, "FeedbackAnswer.Suspended", "Your stars and comments are suspended.");

    /// <summary>The 409 of a member who was told of a refund that is no longer due.</summary>
    public static ApiException<ProblemDetails> RefundNoLongerDue() =>
        Named(409, "Enrollment.RefundNoLongerDue", "The refund you were told of is no longer due. You still hold your seat.");

    /// <summary>The refusal of a class a colleague already agreed to teach.</summary>
    public static ApiException<ProblemDetails> HeldByAColleague() => Named(400, "TrainingSession.HeldByAColleague", ClassHeldByAColleague);

    /// <summary>The refusal of a change of trainer once the class began.</summary>
    public static ApiException<ProblemDetails> ClassHasBegun() =>
        Named(400, "TrainingSession.TrainerSettled", "This class has begun. Its trainer can no longer change.");

    private static ApiException<ProblemDetails> Named(int statusCode, string code, string sentence)
    {
        var exception = Refused(statusCode, sentence);
        exception.Result.AdditionalProperties["domainErrors"] =
            JsonSerializer.SerializeToElement(new[] { new { errorCode = code, errorMessage = sentence } });
        return exception;
    }

    /// <summary>The 409 of a member who confirmed a text the training no longer states.</summary>
    public static ApiException<ProblemDetails> PrerequisitesChanged()
    {
        var exception = Refused(409, "The prerequisites changed since you read them.");
        exception.Result.AdditionalProperties["domainErrors"] = JsonSerializer.SerializeToElement(new[]
        {
            new { errorCode = "Enrollment.PrerequisitesChanged", errorMessage = exception.Result.Detail }
        });
        return exception;
    }

    /// <summary>A validation refusal keyed by field, the way model binding writes one.</summary>
    /// <param name="fields">The field map: each name, and the messages refusing it.</param>
    public static ApiException<ProblemDetails> RefusedWithFieldErrors(
        params (string Field, string[] Messages)[] fields)
    {
        var problem = new ProblemDetails { Title = "One or more validation errors occurred." };

        problem.AdditionalProperties["errors"] = JsonSerializer.SerializeToElement(
            fields.ToDictionary(field => field.Field, field => field.Messages));

        return new ApiException<ProblemDetails>(
            "refused",
            400,
            response: null,
            new Dictionary<string, IEnumerable<string>>(),
            problem,
            innerException: null);
    }

    /// <summary>A bodiless refusal or outage — the bare exception the generator throws.</summary>
    /// <param name="statusCode">The status the API answered.</param>
    public static ApiException Bare(int statusCode) => new(
        $"The HTTP status code of the response was not expected ({statusCode}).",
        statusCode,
        response: null,
        new Dictionary<string, IEnumerable<string>>(),
        innerException: null);

    /// <summary>The 503 nothing answered.</summary>
    public static ApiException Unreachable() => Bare(503);

    /// <summary>The 204 of a read that has nothing to answer, which the generated client throws.</summary>
    public static ApiException NoContent() => Bare(204);

    /// <summary>The 409 of a member whose offer no longer states the terms they reviewed.</summary>
    public static ApiException<ProblemDetails> OfferChanged()
    {
        var exception = Refused(409, "The offer has changed. Review the current dates, delivery and price before transferring.");
        exception.Result.AdditionalProperties["domainErrors"] = JsonSerializer.SerializeToElement(new[]
        {
            new { errorCode = "Enrollment.OfferChanged", errorMessage = exception.Result.Detail }
        });
        return exception;
    }

    /// <summary>The bare 404 an undeclared body arrives as.</summary>
    public static ApiException NotFound() => Bare(404);
}
