using System.Globalization;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TrainingHub.Blazor.Client.Components;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components;

/// <summary>What a member reads in their own space of their warnings and of their right to answer surveys.</summary>
public sealed class FeedbackRightTests : ComponentTest
{
    private readonly Mock<IFeedbackRightClient> _client = new();

    /// <summary>Register the generated client the section reads.</summary>
    public FeedbackRightTests() => Services.AddSingleton(_client.Object);

    /// <summary>
    /// A suspended member first reads when they can answer again, then each warning that is left with its decision, its
    /// end and its ground, although fewer than three remain.
    /// </summary>
    [Fact]
    public void ASuspendedMember_ReadsTheEndFirst_ThenEachActiveWarning()
    {
        Answering(FeedbackRightSamples.Suspended());

        var section = Render<FeedbackRight>();

        section.Find(".th-suspension-end").TextContent
            .Should().Contain("You can give them again from Sunday, 30 May 2027 at 12:00, Brussels time.");
        section.Find(".th-warnings-count").TextContent.Should().Be("Active warnings: 2");
        var warnings = section.FindAll(".th-warning");
        warnings.Should().HaveCount(2);
        warnings[0].TextContent.Should().ContainAll(
            "Answer removed for insulting words", "Decided on Monday, 01 February 2027.", "Ends on Sunday, 02 May 2027 at 12:00, Brussels time.");
        warnings[1].TextContent.Should().ContainAll(
            "Answer removed for insulting words", "Decided on Monday, 01 March 2027.", "Ends on Sunday, 30 May 2027 at 12:00, Brussels time.");
        section.Markup.IndexOf("th-suspension-end", StringComparison.Ordinal)
            .Should().BeLessThan(section.Markup.IndexOf("th-warnings-count", StringComparison.Ordinal));
        section.FindAll(".th-feedback-right-open").Should().BeEmpty();
    }

    /// <summary>What a suspended member may still do is said, and nothing offers to contest, shorten or restore.</summary>
    [Fact]
    public void ASuspendedMember_ReadsWhatIsLeft_AndFindsNothingToContest()
    {
        Answering(FeedbackRightSamples.Suspended());

        var section = Render<FeedbackRight>();

        section.Find(".th-feedback-right-left").TextContent.Should().ContainAll(
            "read your earlier answers and delete them, but not change them", "gone for good", "Nothing else changes in your account.");
        section.FindAll("a, button, input, textarea").Should().BeEmpty();
    }

    /// <summary>Below three warnings the member may answer, and reads the warning that is active.</summary>
    [Fact]
    public void AWarnedMember_MayAnswer_AndReadsThatWarningAlone()
    {
        Answering(FeedbackRightSamples.Warned());

        var section = Render<FeedbackRight>();

        section.Find(".th-feedback-right-open").TextContent.Should().Be("You can answer the surveys of your sessions.");
        section.Find(".th-warnings-count").TextContent.Should().Be("Active warnings: 1");
        section.FindAll(".th-warning").Should().ContainSingle().Which.TextContent.Should().ContainAll(
            "Answer removed for discriminatory words", "Decided on Monday, 01 February 2027.", "Ends on Sunday, 02 May 2027 at 12:00");
        section.FindAll(".th-suspension-end, .th-feedback-right-left").Should().BeEmpty();
    }

    /// <summary>Without a warning, nothing speaks of warnings, of a suspension or of the past.</summary>
    [Fact]
    public void AMemberWithoutAWarning_ReadsOnlyThatTheyMayAnswer()
    {
        Answering(FeedbackRightSamples.Open());

        var section = Render<FeedbackRight>();

        section.FindAll("section > *").Select(part => part.TextContent)
            .Should().Equal("Answering surveys", "You can answer the surveys of your sessions.");
    }

    /// <summary>An end between two minutes reads as the next one, for the suspension and for a warning alike.</summary>
    [Fact]
    public void AnEndBetweenTwoMinutes_ReadsAsTheNextOne()
    {
        var right = FeedbackRightSamples.Suspended();
        right.SuspendedUntil = FeedbackRightSamples.SuspensionEnd.AddSeconds(37);
        right.ActiveWarnings.Last().EndsAt = FeedbackRightSamples.SuspensionEnd.AddSeconds(37);
        Answering(right);

        var section = Render<FeedbackRight>();

        section.Find(".th-suspension-end").TextContent.Should().Contain("at 12:01, Brussels time");
        section.FindAll(".th-warning")[1].TextContent.Should().Contain("at 12:01, Brussels time");
    }

    /// <summary>The section speaks the member's language.</summary>
    [Theory]
    [InlineData("fr", "heure de Bruxelles", "Avertissements actifs : 2", "propos injurieux")]
    [InlineData("ru", "по брюссельскому времени", "Действующие предупреждения: 2", "оскорбительные слова")]
    public void TheSection_SpeaksTheMembersLanguage(string culture, string zone, string count, string ground)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            Answering(FeedbackRightSamples.Suspended());

            var section = Render<FeedbackRight>();

            section.Find(".th-suspension-end").TextContent.Should().ContainAll(
                SessionTimes.Day(FeedbackRightSamples.SuspensionEnd), "12:00", zone);
            section.Find(".th-warnings-count").TextContent.Should().Be(count);
            section.FindAll(".th-warning")[0].TextContent.Should().Contain(ground);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>A pending read shows progress. A failed one says so and can be tried again.</summary>
    [Fact]
    public void AFailedRead_SaysSo_AndCanBeTriedAgain()
    {
        var pending = new TaskCompletionSource<FeedbackRightHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _client.SetupSequence(client => client.GetFeedbackRightAsync()).Returns(pending.Task).ReturnsAsync(FeedbackRightSamples.Open());
        var section = Render<FeedbackRight>();
        section.FindAll(".th-feedback-right-loading").Should().ContainSingle();

        pending.SetException(ApiExceptions.Unreachable());
        section.WaitForAssertion(() => section.Find(".th-feedback-right-failed").TextContent.Should().Contain("could not be loaded"));
        section.FindAll(".th-feedback-right-open, .th-suspension-end").Should().BeEmpty("nothing is known of the member's right");
        section.Find(".th-feedback-right-retry").Click();

        section.WaitForAssertion(() => section.FindAll(".th-feedback-right-open").Should().ContainSingle());
        section.FindAll(".th-feedback-right-failed").Should().BeEmpty();
    }

    private void Answering(FeedbackRightHttpResponse right)
        => _client.Setup(client => client.GetFeedbackRightAsync()).ReturnsAsync(right);
}
