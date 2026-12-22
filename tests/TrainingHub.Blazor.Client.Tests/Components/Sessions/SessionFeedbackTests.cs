using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>What a trainer reads of the survey of a completed session (ADR 0204).</summary>
public sealed class SessionFeedbackTests : ComponentTest
{
    private static readonly DateTimeOffset ClosesAt = new(2027, 7, 14, 7, 0, 0, TimeSpan.Zero);
    private readonly Mock<IFeedbackClient> _client = new();
    private readonly Guid _session = Guid.CreateVersion7();

    /// <summary>Register the generated client the tab reads through.</summary>
    public SessionFeedbackTests() => Services.AddSingleton(_client.Object);

    /// <summary>A closed survey with enough answers shows four figures.</summary>
    [Fact]
    public void AvailableAverages_AreShownByTheme()
    {
        Reading(new SessionFeedbackHttpResponse
        {
            Availability = "Available",
            ClosesAt = ClosesAt,
            Content = 4.2,
            Trainer = 5,
            Organization = 3.5,
            Recommendation = 1
        });

        var tab = Open();

        tab.FindAll("dt").Select(theme => theme.TextContent)
            .Should().Equal("Content", "Trainer", "Organization", "Would you recommend this training?");
        tab.FindAll(".th-feedback-average").Select(average => average.TextContent)
            .Should().Equal("4.2 out of 5", "5.0 out of 5", "3.5 out of 5", "1.0 out of 5");
    }

    /// <summary>An open survey says when its averages come, and nothing about the answers received.</summary>
    [Fact]
    public void AnOpenSurvey_SaysOnlyWhenItCloses()
    {
        Reading(new SessionFeedbackHttpResponse { Availability = "Open", ClosesAt = ClosesAt });

        var tab = Open();

        tab.Find(".th-feedback-open").TextContent.Should().Contain(SessionTimes.Day(ClosesAt));
        tab.FindAll(".th-feedback-average").Should().BeEmpty();
    }

    /// <summary>Below five answers, the trainer reads that there are too few and no number.</summary>
    [Fact]
    public void TooFewAnswers_AreSaidWithoutANumber()
    {
        Reading(new SessionFeedbackHttpResponse { Availability = "TooFewAnswers", ClosesAt = ClosesAt });

        var tab = Open();

        tab.Find(".th-feedback-too-few").TextContent.Should().Be("Too few answers were received to show averages.");
        tab.FindAll(".th-feedback-average").Should().BeEmpty();
    }

    /// <summary>A session completed before the surveys existed has none, which is not a failure.</summary>
    [Fact]
    public void ASessionWithoutASurvey_SaysSo()
    {
        _client.Setup(client => client.GetSessionFeedbackAsync(_session)).ThrowsAsync(ApiExceptions.Refused(404, "Not found"));

        var tab = Open();

        tab.FindAll(".th-feedback-none").Should().ContainSingle();
        tab.FindAll(".th-feedback-failed").Should().BeEmpty();
    }

    /// <summary>A pending read shows progress, and a failed one can be tried again.</summary>
    [Fact]
    public void AFailedRead_CanBeTriedAgain()
    {
        var pending = new TaskCompletionSource<SessionFeedbackHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _client.SetupSequence(client => client.GetSessionFeedbackAsync(_session))
            .Returns(pending.Task)
            .ReturnsAsync(new SessionFeedbackHttpResponse { Availability = "Open", ClosesAt = ClosesAt });
        var tab = Open();
        tab.FindAll(".th-feedback-loading").Should().ContainSingle();

        pending.SetException(ApiExceptions.Unreachable());
        tab.WaitForAssertion(() => tab.FindAll(".th-feedback-failed").Should().ContainSingle());
        tab.Find(".th-feedback-retry").Click();

        tab.WaitForAssertion(() => tab.FindAll(".th-feedback-open").Should().ContainSingle());
    }

    private void Reading(SessionFeedbackHttpResponse feedback)
        => _client.Setup(client => client.GetSessionFeedbackAsync(_session)).ReturnsAsync(feedback);

    private IRenderedComponent<SessionFeedback> Open()
        => Render<SessionFeedback>(parameters => parameters.Add(view => view.TrainingSessionId, _session));
}
