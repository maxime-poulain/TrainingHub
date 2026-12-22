using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Pages.Administration;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages.Administration;

/// <summary>What the administration reads of every surveyed session (ADR 0204).</summary>
public sealed class FeedbackAdministrationTests : ComponentTest
{
    private static readonly DateTimeOffset Start = new(2027, 6, 28, 7, 0, 0, TimeSpan.Zero);
    private readonly Mock<IFeedbackAdministrationClient> _client = new();

    /// <summary>Register the generated client the page reads through.</summary>
    public FeedbackAdministrationTests() => Services.AddSingleton(_client.Object);

    /// <summary>Each session is named with its days and what its survey lets be read.</summary>
    [Fact]
    public void EachSession_IsNamedWithItsDatesAndItsAverages()
    {
        Reading(1, 1, Session("Event storming", new SessionFeedbackHttpResponse
        {
            Availability = "Available",
            Content = 4,
            Trainer = 4,
            Organization = 4,
            Recommendation = 4.5
        }), Session(null, new SessionFeedbackHttpResponse { Availability = "TooFewAnswers" }));

        var page = Render<FeedbackAdministration>();

        var sessions = page.FindAll(".th-feedback-session");
        sessions[0].TextContent.Should().Contain("Event storming").And.Contain(SessionTimes.Day(Start)).And.Contain(SessionTimes.Day(Start.AddDays(1))).And.Contain("4.5 out of 5");
        sessions[1].TextContent.Should().Contain("no longer in the catalog").And.Contain("Too few answers");
        page.FindAll(".th-feedback-pages").Should().BeEmpty();
    }

    /// <summary>A session of one day names that day once.</summary>
    [Fact]
    public void ASessionOfOneDay_NamesItOnce()
    {
        var session = Session("Event storming", new SessionFeedbackHttpResponse { Availability = "TooFewAnswers" });
        session.EndsAt = Start.AddHours(1);
        Reading(1, 1, session);

        Render<FeedbackAdministration>().Find(".th-feedback-dates").TextContent.Should().Be(SessionTimes.Day(Start));
    }

    /// <summary>The eleventh session is on the second page.</summary>
    [Fact]
    public void ASecondPage_IsReadWhenAskedFor()
    {
        Reading(1, 2, Session("First", new SessionFeedbackHttpResponse { Availability = "Open" }));
        Reading(2, 2, Session("Eleventh", new SessionFeedbackHttpResponse { Availability = "Open" }));
        var page = Render<FeedbackAdministration>();

        page.InvokeAsync(() => page.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));

        page.WaitForAssertion(() => page.Find(".th-feedback-session").TextContent.Should().Contain("Eleventh"));
    }

    /// <summary>An answer for the page left behind never replaces the one asked for last.</summary>
    [Fact]
    public async Task AnEarlierPageThatArrivesLast_IsIgnored()
    {
        Reading(1, 3, Session("First", new SessionFeedbackHttpResponse { Availability = "Open" }));
        var slow = new TaskCompletionSource<PagedHttpResponseOfSurveyedSessionHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _client.Setup(client => client.GetSurveyedSessionsAsync(2, 10)).Returns(slow.Task);
        Reading(3, 3, Session("Third", new SessionFeedbackHttpResponse { Availability = "Open" }));
        var page = Render<FeedbackAdministration>();
        var pages = page.FindComponent<MudPagination>().Instance;

        var second = page.InvokeAsync(() => pages.SelectedChanged.InvokeAsync(2));
        await page.InvokeAsync(() => pages.SelectedChanged.InvokeAsync(3));
        slow.SetResult(Page(3, Session("Second", new SessionFeedbackHttpResponse { Availability = "Open" })));
        await second;

        page.Find(".th-feedback-session").TextContent.Should().Contain("Third");
    }

    /// <summary>No survey yet is an empty page, not a failure.</summary>
    [Fact]
    public void WithoutASurvey_ThePageSaysSo()
    {
        Reading(1, 0);

        Render<FeedbackAdministration>().FindAll(".th-feedback-none").Should().ContainSingle();
    }

    /// <summary>A failed read can be tried again.</summary>
    [Fact]
    public void AFailedRead_CanBeTriedAgain()
    {
        _client.SetupSequence(client => client.GetSurveyedSessionsAsync(1, 10))
            .ThrowsAsync(ApiExceptions.Unreachable())
            .ReturnsAsync(Page(1, Session("First", new SessionFeedbackHttpResponse { Availability = "Open" })));
        var page = Render<FeedbackAdministration>();

        page.Find(".th-feedback-retry").Click();

        page.WaitForAssertion(() => page.FindAll(".th-feedback-session").Should().ContainSingle());
    }

    private void Reading(int page, int totalPages, params SurveyedSessionHttpResponse[] sessions)
        => _client.Setup(client => client.GetSurveyedSessionsAsync(page, 10)).ReturnsAsync(Page(totalPages, sessions));

    private static PagedHttpResponseOfSurveyedSessionHttpResponse Page(int totalPages, params SurveyedSessionHttpResponse[] sessions)
        => new() { Items = [.. sessions], TotalPages = totalPages };

    private static SurveyedSessionHttpResponse Session(string? title, SessionFeedbackHttpResponse feedback) => new()
    {
        TrainingSessionId = Guid.CreateVersion7(),
        TrainingTitle = title,
        StartsAt = Start,
        EndsAt = Start.AddDays(1),
        Feedback = feedback
    };
}
