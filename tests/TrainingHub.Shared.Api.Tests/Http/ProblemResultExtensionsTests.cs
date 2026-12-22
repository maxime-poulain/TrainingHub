using System.Globalization;
using AwesomeAssertions;
using TrainingHub.Shared.Api.Contracts.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using TrainingHub.Shared.Api.Http;

namespace TrainingHub.Shared.Api.Tests.Http;

/// <summary>
/// Behavior covered for the problem funnel's language: each refusal answered in the request's
/// culture where the catalog knows its code, and left as authored everywhere else (ADR 0089).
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
        var problem = ProblemFor("fr", Refusal("Trainer.AlreadySuspended", "This trainer is already suspended."));

        problem.Detail.Should().Be("Ce formateur est déjà suspendu.",
            "the funnel is the API's one translation point, and the summary follows the first entry");
        Entries(problem).Single().ErrorMessage.Should().Be("Ce formateur est déjà suspendu.");
        Entries(problem).Single().ErrorCode.Should().Be("Trainer.AlreadySuspended",
            "the code never moves — a client branching on it keeps its logic in every language");
    }

    /// <summary>
    /// An english request, reads the domains sentence verbatim.
    /// </summary>
    [Fact]
    public void AnEnglishRequest_ReadsTheDomainsSentenceVerbatim()
    {
        var problem = ProblemFor("en", Refusal("Trainer.AlreadySuspended", "This trainer is already suspended."));

        problem.Detail.Should().Be("This trainer is already suspended.",
            "the neutral entries restate the domain's sentences verbatim, so the English wire " +
            "is byte-identical to what the domain wrote");
    }

    /// <summary>
    /// A code the catalog does not know, keeps the authored sentence.
    /// </summary>
    [Fact]
    public void ACodeTheCatalogDoesNotKnow_KeepsTheAuthoredSentence()
    {
        var problem = ProblemFor("fr", Refusal("NotFound", "Training with id `42` not found."));

        problem.Detail.Should().Be("Training with id `42` not found.",
            "a miss keeps the layer's own sentence — the codes whose messages interpolate " +
            "runtime values and the codes several sentences share stay as authored (ADR 0089)");
    }

    /// <summary>
    /// Every entry is answered, not just the first.
    /// </summary>
    [Fact]
    public void EveryEntryIsAnswered_NotJustTheFirst()
    {
        var problem = ProblemFor(
            "fr",
            Refusal("Trainer.AlreadySuspended", "This trainer is already suspended."),
            Refusal("NotFound", "Trainer with id `7` not found."));

        var entries = Entries(problem);

        entries.Should().HaveCount(2, "translation rewrites sentences, never the set of refusals");
        entries[0].ErrorMessage.Should().Be("Ce formateur est déjà suspendu.");
        entries[1].ErrorMessage.Should().Be("Trainer with id `7` not found.",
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

        var controller = new Probe
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { RequestServices = services }
            }
        };
        controller.HttpContext.Request.Path = "/trainings";

        var result = (ObjectResult)controller.Problem(
            StatusCodes.Status409Conflict,
            [Refusal("Trainer.AlreadySuspended", "This trainer is already suspended.")]);

        var problem = (ProblemDetails)result.Value!;

        problem.Detail.Should().Be("This trainer is already suspended.",
            "a missing catalog is a passthrough, never a failure");
        Entries(problem).Single().ErrorMessage.Should().Be("This trainer is already suspended.");
    }

    /// <summary>Keep the conflicting interval in the private refusal in each language.</summary>
    [Theory]
    [InlineData("en", "You already have a commitment")]
    [InlineData("fr", "Vous avez déjà un engagement")]
    [InlineData("ru", "У вас уже есть занятие")]
    public void CommitmentConflictKeepsTheInterval(string language, string beginning)
    {
        const string interval = "2026-03-10T09:00Z/2026-03-10T11:00Z";
        var problem = ProblemFor(language, Refusal("TrainingSession.CommitmentConflict", interval));

        problem.Detail.Should().StartWith(beginning).And.Contain(interval);
        Entries(problem).Single().ErrorMessage.Should().Be(problem.Detail);
    }

    /// <summary>
    /// A second invitation, a reconfirmation that lost a race, a declined class and an unreadable
    /// photo each have a code of their own, so each is translated without rewriting the sentences
    /// other refusals share.
    /// </summary>
    [Theory]
    [InlineData("TrainingSession.AlreadyInvited", "en", "This member already holds an invitation.")]
    [InlineData("TrainingSession.AlreadyInvited", "fr", "Ce membre a déjà reçu une invitation.")]
    [InlineData("TrainingSession.AlreadyInvited", "ru", "Этот участник уже получил приглашение.")]
    [InlineData("Enrollment.ReconfirmationOutdated", "en", "The schedule or enrollment changed. Review your enrollment.")]
    [InlineData("Enrollment.ReconfirmationOutdated", "fr", "L’horaire ou l’inscription a changé. Consultez votre inscription.")]
    [InlineData("Enrollment.ReconfirmationOutdated", "ru", "Расписание или запись изменились. Проверьте свою запись.")]
    [InlineData("Enrollment.ProposalChanged", "en", "The date of this class changed since you read it. Review the latest one before answering.")]
    [InlineData("Enrollment.ProposalChanged", "fr", "La date de cette séance a changé depuis que vous l’avez lue. Consultez la plus récente avant de répondre.")]
    [InlineData("Enrollment.ProposalChanged", "ru", "Дата этого занятия изменилась с тех пор, как вы её видели. Проверьте последнюю дату, прежде чем отвечать.")]
    [InlineData("Enrollment.NothingToDecline", "en", "Only a class moved since you enrolled, before it began, can be declined.")]
    [InlineData("Enrollment.NothingToDecline", "fr", "Seule une séance déplacée depuis votre inscription, avant d’avoir commencé, peut être refusée.")]
    [InlineData("Enrollment.NothingToDecline", "ru", "Отказаться можно только от занятия, которое перенесли после вашей записи и до его начала.")]
    [InlineData("Enrollment.DeclineTooLate", "en", "This class has started. It can no longer be declined.")]
    [InlineData("Enrollment.DeclineTooLate", "fr", "Cette séance a commencé. Elle ne peut plus être refusée.")]
    [InlineData("Enrollment.DeclineTooLate", "ru", "Это занятие уже началось. Отказаться от него больше нельзя.")]
    [InlineData("Enrollment.OccurrenceDeclined", "en", "You already declined this class. Your seat for it was given back.")]
    [InlineData("Enrollment.OccurrenceDeclined", "fr", "Vous avez déjà refusé cette séance. Votre place y a été rendue.")]
    [InlineData("Enrollment.OccurrenceDeclined", "ru", "Вы уже отказались от этого занятия. Ваше место на нём освобождено.")]
    [InlineData("Trainer.PhotoUnreadable", "en", "This photo cannot be read: the file is damaged. Choose another one.")]
    [InlineData("Trainer.PhotoUnreadable", "fr", "Cette photo est illisible : le fichier est endommagé. Choisissez-en une autre.")]
    [InlineData("Trainer.PhotoUnreadable", "ru", "Не удалось прочитать это фото: файл повреждён. Выберите другое.")]
    public void ARefusalWithItsOwnCode_IsReadInEachLanguage(string code, string language, string sentence)
        => ProblemFor(language, Refusal(code, "As authored.")).Detail.Should().Be(sentence);

    /// <summary>One refusal, as the application layer would have reported it.</summary>
    private static ErrorHttpResponse Refusal(string code, string message) =>
        new() { ErrorCode = code, ErrorMessage = message };

    /// <summary>The domainErrors extension, read back as the funnel wrote it.</summary>
    private static IReadOnlyList<ErrorHttpResponse> Entries(ProblemDetails problem) =>
        (IReadOnlyList<ErrorHttpResponse>)problem.Extensions[ProblemResultExtensions.DomainErrorsExtension]!;

    /// <summary>Runs the funnel under a culture, against the real localizer, and restores it.</summary>
    private static ProblemDetails ProblemFor(string language, params ErrorHttpResponse[] errors)
    {
        using var services = new ServiceCollection()
            .AddLogging()
            .AddLocalization()
            .BuildServiceProvider();

        var controller = new Probe
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { RequestServices = services }
            }
        };
        controller.HttpContext.Request.Path = "/trainings";

        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

        try
        {
            var result = (ObjectResult)controller.Problem(StatusCodes.Status409Conflict, errors);

            return (ProblemDetails)result.Value!;
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>The barest controller the extension can be exercised through.</summary>
    private sealed class Probe : ControllerBase;
}
