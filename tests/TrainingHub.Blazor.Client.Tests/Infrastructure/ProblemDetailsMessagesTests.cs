using System.Globalization;
using System.Text.Json;
using AwesomeAssertions;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Infrastructure;

/// <summary>
/// The one reader of both problem-document envelopes this API publishes (ADR 0004, ADR 0012).
/// </summary>
/// <remarks>
/// The payloads here are the wire truth, not inventions: the validation document is what model
/// binding answers for an empty title, and the business document is what a duplicate title
/// answers — <c>domainErrors</c> carrying every code, <c>detail</c> repeating only the first.
/// </remarks>
public sealed class ProblemDetailsMessagesTests
{
    /// <summary>
    /// Read, a validation document, answers every field message.
    /// </summary>
    [Fact]
    public void Read_AValidationDocument_AnswersEveryFieldMessage()
    {
        var problem = new ProblemDetails
        {
            Title = "One or more validation errors occurred.",
            Status = 400
        };

        problem.AdditionalProperties["errors"] = JsonSerializer.SerializeToElement(
            new Dictionary<string, string[]>
            {
                ["Title"] =
                [
                    "The Title field is required.",
                    "The field Title must be a string with a minimum length of 5 and a maximum length of 100."
                ],
                ["Description"] = ["The Description field is required."]
            });

        ProblemDetailsMessages.Read(problem, "fallback").Should().Equal(
            "The Title field is required.",
            "The field Title must be a string with a minimum length of 5 and a maximum length of 100.",
            "The Description field is required.");
    }

    /// <summary>
    /// Read, a business document, answers every domain error rather than the first alone.
    /// </summary>
    [Fact]
    public void Read_ABusinessDocument_AnswersEveryDomainError()
    {
        var problem = new ProblemDetails
        {
            Status = 409,
            Detail = "A training with the same title already exists for this trainer."
        };

        problem.AdditionalProperties["domainErrors"] = JsonSerializer.SerializeToElement(new[]
        {
            new
            {
                errorMessage = "A training with the same title already exists for this trainer.",
                errorCode = "Training.DuplicateTitle"
            },
            new
            {
                errorMessage = "The catalog is full for this trainer.",
                errorCode = "Trainer.CatalogFull"
            }
        });

        ProblemDetailsMessages.Read(problem, "fallback").Should().Equal(
            "A training with the same title already exists for this trainer.",
            "The catalog is full for this trainer.");
    }

    /// <summary>
    /// A class at the hours of another one is refused with the interval in UTC. A person reads it as every other
    /// date on the screen, in Brussels time and in their language, in winter and in summer (USR-17).
    /// </summary>
    /// <param name="culture">The reader's language.</param>
    /// <param name="answered">What the API answers.</param>
    /// <param name="read">What the person reads.</param>
    [Theory]
    [InlineData("en", "You already have a commitment during this time (UTC) — 2027-05-10T07:00Z/2027-05-10T09:00Z.",
        "You already have a commitment during this time — Monday, May 10, 2027, 9:00 AM – 11:00 AM.")]
    [InlineData("fr", "Vous avez déjà un engagement sur ce créneau (UTC) — 2027-01-11T08:00Z/2027-01-11T10:30Z.",
        "Vous avez déjà un engagement sur ce créneau — lundi 11 janvier 2027, 09:00 – 11:30.")]
    [InlineData("ru", "У вас уже есть занятие в это время (UTC) — 2027-05-09T22:00Z/2027-05-10T09:00Z.",
        "У вас уже есть занятие в это время — понедельник, 10 мая 2027 г., 00:00 – 11:00.")]
    public void Read_ACommitmentConflict_SaysTheHoursInBrusselsTime(string culture, string answered, string read)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            ProblemDetailsMessages.Read(ApiExceptions.CommitmentConflict(answered).Result, "fallback")
                .Single().Replace('\u202f', ' ').Replace('\u00a0', ' ').Should().Be(read);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// An interval this page cannot read stays as the API wrote it, and so does the same text under another code.
    /// </summary>
    [Fact]
    public void Read_AnythingButACommitmentConflict_ChangesNoWord()
    {
        const string unreadable = "You already have a commitment during this time (UTC) — 2027-13-10T07:00Z/2027-13-10T09:00Z.";
        const string readable = "You already have a commitment during this time (UTC) — 2027-05-10T07:00Z/2027-05-10T09:00Z.";

        ProblemDetailsMessages.Read(ApiExceptions.CommitmentConflict(unreadable).Result, "fallback").Should().Equal(unreadable);
        ProblemDetailsMessages.Read(ApiExceptions.RefusedWithDomainErrors(400, readable).Result, "fallback").Should().Equal(readable);
    }

    /// <summary>
    /// Read, a document with empty extensions, answers the detail.
    /// </summary>
    [Fact]
    public void Read_ADocumentWithEmptyExtensions_AnswersTheDetail()
    {
        var problem = new ProblemDetails { Detail = "The one sentence the document leads with." };

        problem.AdditionalProperties["errors"] = JsonSerializer.SerializeToElement(
            new Dictionary<string, string[]>());
        problem.AdditionalProperties["domainErrors"] = JsonSerializer.SerializeToElement(
            Array.Empty<object>());

        ProblemDetailsMessages.Read(problem, "fallback")
            .Should().Equal("The one sentence the document leads with.");
    }

    /// <summary>
    /// Read, a document with only a title, answers the title.
    /// </summary>
    [Fact]
    public void Read_ADocumentWithOnlyATitle_AnswersTheTitle() =>
        ProblemDetailsMessages.Read(new ProblemDetails { Title = "Conflict" }, "fallback")
            .Should().Equal("Conflict");

    /// <summary>
    /// Read, a document saying nothing, answers the fallback.
    /// </summary>
    [Fact]
    public void Read_ADocumentSayingNothing_AnswersTheFallback() =>
        ProblemDetailsMessages.Read(new ProblemDetails(), "The request was rejected.")
            .Should().Equal("The request was rejected.");
}
