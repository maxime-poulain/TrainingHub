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

/// <summary>What a trainer reads of the survey of a completed session (ADR 0220).</summary>
public sealed class SessionFeedbackTests : ComponentTest
{
    private static readonly DateTimeOffset ClosesAt = new(2027, 7, 14, 7, 0, 0, TimeSpan.Zero);
    private readonly Mock<IFeedbackClient> _client = new();
    private readonly Guid _session = Guid.CreateVersion7();

    /// <summary>Register the generated client the tab reads through.</summary>
    public SessionFeedbackTests() => Services.AddSingleton(_client.Object);

    /// <summary>From the first answer on, the trainer reads an average for themselves and one for the training.</summary>
    [Fact]
    public void BothAverages_AreShownFromTheFirstAnswer()
    {
        Reading(new SessionFeedbackHttpResponse { ClosesAt = DateTimeOffset.UtcNow.AddDays(3), Trainer = 5, Training = 4.2 });

        var tab = Open();

        tab.FindAll("dt").Select(subject => subject.TextContent).Should().Equal("Trainer", "Training");
        tab.FindAll(".th-feedback-average").Select(average => average.TextContent).Should().Equal("5.0 out of 5", "4.2 out of 5");
        tab.FindAll(".th-feedback-no-answers").Should().BeEmpty();
    }

    /// <summary>While nobody has answered, the trainer reads that rather than a zero.</summary>
    [Fact]
    public void WithoutAnAnswer_NoAverageIsShown()
    {
        Reading(new SessionFeedbackHttpResponse { ClosesAt = DateTimeOffset.UtcNow.AddDays(3) });

        var tab = Open();

        tab.Find(".th-feedback-no-answers").TextContent.Should().Be("Nobody has answered this survey.");
        tab.FindAll(".th-feedback-average").Should().BeEmpty();
        tab.Markup.Should().NotContain("out of 5");
    }

    /// <summary>The trainer reads until when the averages can still change, then that the survey is closed.</summary>
    [Theory]
    [InlineData(1, "The survey is open until")]
    [InlineData(-1, "The survey closed on")]
    public void TheClosing_IsSaidBeforeAndAfter(int minutes, string sentence)
    {
        var closesAt = DateTimeOffset.UtcNow.AddMinutes(minutes);
        Reading(new SessionFeedbackHttpResponse { ClosesAt = closesAt, Trainer = 5, Training = 4 });

        Open().Find(".th-feedback-closing").TextContent.Should().Contain(sentence).And.Contain(SessionTimes.Day(closesAt));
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
            .ReturnsAsync(new SessionFeedbackHttpResponse { ClosesAt = ClosesAt });
        var tab = Open();
        tab.FindAll(".th-feedback-loading").Should().ContainSingle();

        pending.SetException(ApiExceptions.Unreachable());
        tab.WaitForAssertion(() => tab.FindAll(".th-feedback-failed").Should().ContainSingle());
        tab.Find(".th-feedback-retry").Click();

        tab.WaitForAssertion(() => tab.FindAll(".th-feedback-no-answers").Should().ContainSingle());
    }

    private void Reading(SessionFeedbackHttpResponse feedback)
        => _client.Setup(client => client.GetSessionFeedbackAsync(_session)).ReturnsAsync(feedback);

    private IRenderedComponent<SessionFeedback> Open()
        => Render<SessionFeedback>(parameters => parameters.Add(view => view.TrainingSessionId, _session));
}
