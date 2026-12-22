using System.Globalization;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Account;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>The page a participant answers the survey of a completed session on (ADR 0204).</summary>
public sealed class FeedbackTests : ComponentTest
{
    private static readonly DateTimeOffset ClosesAt = new(2027, 7, 14, 7, 0, 0, TimeSpan.Zero);
    private readonly Mock<IEnrollmentClient> _client = new();
    private readonly Guid _id = Guid.CreateVersion7();

    /// <summary>Register the generated client used by the member page.</summary>
    public FeedbackTests() => Services.AddSingleton(_client.Object);

    /// <summary>
    /// AC-ENR-79. Before the button, the page says in the participant's language that the answer is kept without a name and is final.
    /// </summary>
    [Theory]
    [InlineData("en", "added to totals without your name", "cannot be read back, changed or withdrawn", "Send my answer")]
    [InlineData("fr", "à des totaux, sans votre nom", "ni relue, ni modifiée, ni retirée", "Envoyer ma réponse")]
    [InlineData("ru", "к итогам без вашего имени", "нельзя просмотреть, изменить или отозвать", "Отправить ответ")]
    public void BeforeSending_ThePageSaysTheAnswerIsAnonymousAndFinal(string culture, string anonymous, string final, string send)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            Reading(Invited());

            var page = Open();

            page.Find(".th-feedback-anonymity").TextContent.Should().Contain(anonymous).And.Contain(final);
            page.Find(".th-feedback-deadline").TextContent.Should().Contain(SessionTimes.Day(ClosesAt)).And.Contain(SessionTimes.Time(ClosesAt));
            page.Find(".th-feedback-send").TextContent.Trim().Should().Be(send);
            page.Find(".th-feedback-training").TextContent.Should().Be("Event storming");
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>The four ratings are needed, each goes under its own theme, and the page then says the answer counted.</summary>
    [Fact]
    public void FourRatings_AreSentUnderTheirThemes_AndTheAnswerIsAcknowledged()
    {
        Reading(Invited(), Invited(answered: true));
        GiveFeedbackHttpRequest? sent = null;
        _client.Setup(client => client.GiveFeedbackAsync(_id, It.IsAny<GiveFeedbackHttpRequest>()))
            .Callback<Guid, GiveFeedbackHttpRequest>((_, request) => sent = request)
            .Returns(Task.CompletedTask);
        var page = Open();

        Rate(page, 5, 4, 3);
        page.Find(".th-feedback-send").HasAttribute("disabled").Should().BeTrue();
        Rate(page, 5, 4, 3, 2);
        page.Find(".th-feedback-send").Click();

        sent.Should().BeEquivalentTo(new GiveFeedbackHttpRequest { Content = 5, Trainer = 4, Organization = 3, Recommendation = 2 });
        page.WaitForAssertion(() => page.FindAll(".th-feedback-answered").Should().ContainSingle());
        page.FindAll(".th-feedback-send").Should().BeEmpty();
    }

    /// <summary>Another answer at the same moment costs a second click, and the ratings are still there.</summary>
    [Fact]
    public void AnAnswerThatLostARace_IsSentAgainWithTheSameRatings()
    {
        Reading(Invited());
        _client.Setup(client => client.GiveFeedbackAsync(_id, It.IsAny<GiveFeedbackHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(409, "The survey changed."));
        var page = Open();

        Rate(page, 5, 4, 3, 2);
        page.Find(".th-feedback-send").Click();

        page.WaitForAssertion(() => page.Find(".th-feedback-refused").TextContent.Should().Contain("was not counted"));
        page.Find(".th-feedback-send").HasAttribute("disabled").Should().BeFalse();
    }

    /// <summary>A second tab finds the answer the first one sent, and says so rather than show a refusal.</summary>
    [Fact]
    public void AnAnswerAlreadySentFromAnotherTab_IsAcknowledged()
    {
        Reading(Invited(), Invited(answered: true));
        _client.Setup(client => client.GiveFeedbackAsync(_id, It.IsAny<GiveFeedbackHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(409, "You have already answered."));
        var page = Open();

        Rate(page, 5, 4, 3, 2);
        page.Find(".th-feedback-send").Click();

        page.WaitForAssertion(() => page.FindAll(".th-feedback-answered").Should().ContainSingle());
        page.FindAll(".th-feedback-refused").Should().BeEmpty();
    }

    /// <summary>A page left open past the deadline shows the refusal, and no longer the form.</summary>
    [Fact]
    public void ASurveyThatClosedMeanwhile_ShowsWhyAndRemovesTheForm()
    {
        Reading(Invited(), new EnrollmentHttpResponse());
        _client.Setup(client => client.GiveFeedbackAsync(_id, It.IsAny<GiveFeedbackHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, "This survey is closed."));
        var page = Open();

        Rate(page, 5, 4, 3, 2);
        page.Find(".th-feedback-send").Click();

        page.WaitForAssertion(() => page.Find(".th-feedback-refused").TextContent.Should().Contain("closed"));
        page.FindAll(".th-feedback-none").Should().ContainSingle();
        page.FindAll(".th-feedback-send").Should().BeEmpty();
    }

    /// <summary>An outage while sending keeps the form and says what to do.</summary>
    [Fact]
    public void AnOutageWhileSending_KeepsTheForm()
    {
        Reading(Invited());
        _client.Setup(client => client.GiveFeedbackAsync(_id, It.IsAny<GiveFeedbackHttpRequest>())).ThrowsAsync(ApiExceptions.Unreachable());
        var page = Open();

        Rate(page, 1, 1, 1, 1);
        page.Find(".th-feedback-send").Click();

        page.WaitForAssertion(() => page.Find(".th-feedback-refused").TextContent.Should().Contain("Try again"));
        page.FindAll(".th-feedback-theme").Should().HaveCount(4);
    }

    /// <summary>Without an invitation the page explains who is asked.</summary>
    [Fact]
    public void WithoutAnInvitation_ThePageExplainsWhoIsAsked()
    {
        Reading(new EnrollmentHttpResponse());

        Open().Find(".th-feedback-none").TextContent.Should().Contain("14 days").And.Contain("one class or more");
    }

    /// <summary>A pending read shows progress, and a failed one can be tried again.</summary>
    [Fact]
    public void AFailedRead_CanBeTriedAgain()
    {
        var pending = new TaskCompletionSource<EnrollmentHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _client.SetupSequence(client => client.GetEnrollmentByIdAsync(_id)).Returns(pending.Task).ReturnsAsync(Invited());
        var page = Open();
        page.FindAll(".th-feedback-loading").Should().ContainSingle();

        pending.SetException(ApiExceptions.Unreachable());
        page.WaitForAssertion(() => page.FindAll(".th-feedback-failed").Should().ContainSingle());
        page.Find(".th-feedback-retry").Click();

        page.WaitForAssertion(() => page.FindAll(".th-feedback-theme").Should().HaveCount(4));
    }

    private static EnrollmentHttpResponse Invited(bool answered = false) => new()
    {
        AgreedTitle = "Event storming",
        Feedback = new FeedbackInvitationHttpResponse { ClosesAt = ClosesAt, Answered = answered }
    };

    // The last read is repeated, as the server would.
    private void Reading(params EnrollmentHttpResponse[] reads)
    {
        var rest = new Queue<EnrollmentHttpResponse>(reads);
        _client.Setup(client => client.GetEnrollmentByIdAsync(_id)).ReturnsAsync(() => rest.Count > 1 ? rest.Dequeue() : rest.Peek());
    }

    private IRenderedComponent<Feedback> Open() => Render<Feedback>(parameters => parameters.Add(view => view.EnrollmentId, _id));

    private static void Rate(IRenderedComponent<Feedback> page, params int[] ratings)
    {
        for (var theme = 0; theme < ratings.Length; theme++)
        {
            page.FindAll(".th-feedback-theme")[theme].QuerySelectorAll("input[type=radio]")[ratings[theme] - 1].Click();
        }
    }
}
