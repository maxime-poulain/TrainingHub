using AwesomeAssertions;
using TrainingHub.Shared.Api.Contracts.Errors;
using TrainingHub.Shared.Common.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using TrainingHub.Shared.Api.Http;

namespace TrainingHub.Shared.Api.Tests.Http;

/// <summary>
/// Behavior covered for the problem funnel's language: each refusal answered in the request's
/// culture where the catalog knows its sentence, with the values it carries, and left as authored
/// everywhere else (ADR 0089, ADR 0218).
/// </summary>
/// <remarks>
/// Through the real localizer over the real satellite assemblies, because the lookup-or-fallback
/// split is the decision under test and a substitute would only prove that something was called.
/// The culture is set per fact and restored in the same fact.
/// </remarks>
public sealed class ProblemResultExtensionsTests
{
    /// <summary>
    /// A cataloged code, answers the requests language.
    /// </summary>
    [Fact]
    public void ACatalogedCode_AnswersTheRequestsLanguage()
    {
        var problem = LocalizedProblem.For("fr", new Error(ErrorCodes.ConcurrencyConflict, "This invitation has ended."));

        problem.Detail.Should().Be("Cette invitation n’est plus valable.",
            "the funnel is the API's one translation point, and the summary follows the first entry");
        problem.DomainErrors().Single().ErrorMessage.Should().Be("Cette invitation n’est plus valable.");
        problem.DomainErrors().Single().ErrorCode.Should().Be("ConcurrencyConflict",
            "the code never moves — a client branching on it keeps its logic in every language");
    }

    /// <summary>
    /// An english request, reads the domains sentence verbatim.
    /// </summary>
    [Fact]
    public void AnEnglishRequest_ReadsTheDomainsSentenceVerbatim()
    {
        var problem = LocalizedProblem.For("en", new Error(ErrorCodes.ConcurrencyConflict, "This invitation has ended."));

        problem.Detail.Should().Be("This invitation has ended.",
            "the neutral entries restate the domain's sentences verbatim, so the English wire " +
            "is byte-identical to what the domain wrote");
    }

    /// <summary>
    /// A sentence the catalog does not know, keeps the authored one.
    /// </summary>
    [Fact]
    public void ASentenceTheCatalogDoesNotKnow_KeepsTheAuthoredOne()
    {
        var problem = LocalizedProblem.For("fr", new Error(ErrorCodes.NotFound, "Nobody translated {this} sentence."));

        problem.Detail.Should().Be("Nobody translated {this} sentence.",
            "a miss keeps the layer's own sentence, and never fails the refusal (ADR 0089)");
    }

    /// <summary>
    /// A refusal that carries a value, is read in each language with that value.
    /// </summary>
    [Theory]
    [InlineData("en", "Training with id `42` not found.")]
    [InlineData("fr", "La formation avec l’identifiant `42` est introuvable.")]
    [InlineData("ru", "Тренинг с идентификатором `42` не найден.")]
    public void ARefusalThatCarriesAValue_IsReadInEachLanguage(string language, string sentence)
    {
        const int id = 42;

        LocalizedProblem.For(language, new Error(ErrorCodes.NotFound, $"Training with id `{id}` not found."))
            .Detail.Should().Be(sentence);
    }

    /// <summary>
    /// A code that raises several sentences, answers the one that was raised.
    /// </summary>
    [Theory]
    [InlineData("The participant already holds a seat.", "Le participant a déjà une place.")]
    [InlineData("Who teaches this class has changed.", "Le formateur de cette séance a changé.")]
    public void ACodeThatRaisesSeveralSentences_AnswersTheOneThatWasRaised(string authored, string sentence)
    {
        var problem = LocalizedProblem.For("fr", new Error(ErrorCodes.ConcurrencyConflict, authored));

        problem.Detail.Should().Be(sentence);
        problem.DomainErrors().Single().ErrorCode
            .Should().Be("ConcurrencyConflict", "the name of the entry never reaches the wire");
    }

    /// <summary>
    /// The item and the acknowledgment of a refusal, survive its translation.
    /// </summary>
    [Fact]
    public void TheItemAndTheAcknowledgment_SurviveTheTranslation()
    {
        var problem = LocalizedProblem.For("fr", new Error(ErrorCodes.ConcurrencyConflict, "This invitation has ended.")
        {
            ItemIndex = 3,
            Acknowledgment = "seen"
        });

        problem.DomainErrors().Single().Should().BeEquivalentTo(new ErrorHttpResponse
        {
            ErrorCode = "ConcurrencyConflict",
            ErrorMessage = "Cette invitation n’est plus valable.",
            ItemIndex = 3,
            Acknowledgment = "seen"
        });
    }

    /// <summary>
    /// Every entry is answered, not just the first.
    /// </summary>
    [Fact]
    public void EveryEntryIsAnswered_NotJustTheFirst()
    {
        var problem = LocalizedProblem.For(
            "fr",
            new Error(ErrorCodes.ConcurrencyConflict, "This invitation has ended."),
            new Error(ErrorCodes.NotFound, "Nobody translated this sentence."));

        var entries = problem.DomainErrors();

        entries.Should().HaveCount(2, "translation rewrites sentences, never the set of refusals");
        entries[0].ErrorMessage.Should().Be("Cette invitation n’est plus valable.");
        entries[1].ErrorMessage.Should().Be("Nobody translated this sentence.",
            "each entry is looked up on its own, so a miss beside a hit stays as authored");
    }

    /// <summary>
    /// A host without localization, keeps every authored sentence.
    /// </summary>
    /// <remarks>
    /// The funnel resolves its catalog as an optional service on purpose: a host that never
    /// called <c>AddApiLocalization</c> must answer the sentences the layers wrote rather than
    /// throw on its first refusal. The container here registers nothing at all, which is that
    /// host at its barest.
    /// </remarks>
    [Fact]
    public void AHostWithoutLocalization_KeepsEveryAuthoredSentence()
    {
        using var services = new ServiceCollection().BuildServiceProvider();

        var controller = new LocalizedProblem.Probe
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { RequestServices = services }
            }
        };
        controller.HttpContext.Request.Path = "/trainings";

        var result = (ObjectResult)controller.Problem(
            StatusCodes.Status409Conflict,
            [new Error(ErrorCodes.ConcurrencyConflict, "This invitation has ended.")]);

        var problem = (ProblemDetails)result.Value!;

        problem.Detail.Should().Be("This invitation has ended.",
            "a missing catalog is a passthrough, never a failure");
        problem.DomainErrors().Single().ErrorMessage.Should().Be("This invitation has ended.");
    }
}
