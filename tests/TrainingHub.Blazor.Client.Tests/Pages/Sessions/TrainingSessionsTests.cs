using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TrainingHub.Blazor.Client.Pages.Sessions;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages.Sessions;

/// <summary>
/// The sessions a trainer gives of one training, reached from the training.
/// </summary>
public sealed class TrainingSessionsTests : ComponentTest
{
    private static readonly Guid TrainingId = Guid.CreateVersion7();

    private readonly Mock<ITrainingSessionClient> _sessions = new();
    private readonly Mock<ITrainingClient> _trainings = new();

    /// <summary>Registers the clients, the training answering its title.</summary>
    public TrainingSessionsTests()
    {
        Services.AddSingleton(_sessions.Object);
        Services.AddSingleton(_trainings.Object);
        _trainings
            .Setup(client => client.GetTrainingByIdAsync(TrainingId))
            .ReturnsAsync(TrainingSessionSamples.Training(TrainingId, "Domain-Driven Design"));
    }

    /// <summary>
    /// Each session reads its status, its days and the seats taken, and leads to its own page.
    /// </summary>
    [Fact]
    public void EachSession_ReadsItsStandingAndItsDays()
    {
        var published = TrainingSessionSamples.Published(TrainingId, seatsTaken: 3);
        Listing(TrainingSessionSamples.Draft(TrainingId), published);

        var page = RenderPage();

        page.WaitForAssertion(() => page.FindAll(".th-session-card").Should().HaveCount(2));
        page.Find(".th-sessions-title").TextContent.Trim().Should().Be("Sessions of Domain-Driven Design");
        page.FindAll(".th-session-status").Select(chip => chip.TextContent.Trim()).Should().Equal("Draft", "Published");
        page.FindAll(".th-day").Should().HaveCount(3);
        page.Find(".th-session-seats").TextContent.Trim().Should().Be("Seats taken in the room: 3 of 12");
        page.Find(".th-session-remote").TextContent.Trim().Should().Be("Remote participants: 0");
        page.FindAll(".th-session-manage")[1].GetAttribute("href").Should().Be($"/sessions/{published.Id}");
    }

    /// <summary>
    /// The room reads as full as its fullest day: a participant may come to the room for one day
    /// alone, and that day is the one a new seat in the room has to fit in (ADR 0142).
    /// </summary>
    [Fact]
    public void TheRoom_ReadsAsFullAsItsFullestDay()
    {
        var published = TrainingSessionSamples.Published(TrainingId, seatsTaken: 3);
        published.Occurrences.Last().OnsiteSeatsTaken = 5;
        Listing(published);

        var page = RenderPage();

        page.WaitForAssertion(() => page.Find(".th-session-seats").TextContent.Trim()
            .Should().Be("Seats taken in the room: 5 of 12"));
    }

    /// <summary>A training with no session yet says what planning one is for.</summary>
    [Fact]
    public void NoSession_SaysWhatPlanningOneIsFor()
    {
        Listing();

        var page = RenderPage();

        page.WaitForAssertion(() => page.FindAll(".th-sessions-none").Should().ContainSingle());
    }

    /// <summary>Planning a session starts a draft and opens it.</summary>
    [Fact]
    public void PlanningASession_StartsADraftAndOpensIt()
    {
        Listing();
        var sessionId = Guid.CreateVersion7();
        _sessions
            .Setup(client => client.CreateTrainingSessionAsync(It.Is<CreateTrainingSessionHttpRequest>(request => request.TrainingId == TrainingId)))
            .ReturnsAsync(sessionId);
        var navigation = Services.GetRequiredService<NavigationManager>();
        var page = RenderPage();
        page.WaitForAssertion(() => page.FindAll(".th-sessions-none").Should().ContainSingle());

        page.Find(".th-sessions-plan").TextContent.Trim().Should().Be("Create a session");
        page.Find(".th-sessions-plan").Click();

        page.WaitForAssertion(() => navigation.Uri.Should().Be($"http://localhost/sessions/{sessionId}"));
    }

    /// <summary>A list that could not be read says so, and still offers to plan a session.</summary>
    [Fact]
    public void AnUnreadableList_SaysSo()
    {
        _sessions
            .Setup(client => client.GetTrainingSessionsByTrainingAsync(TrainingId, It.IsAny<int?>(), It.IsAny<int?>()))
            .ThrowsAsync(new HttpRequestException("down"));

        var page = RenderPage();

        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("The sessions could not be loaded. Try again in a moment."));
        page.FindAll(".th-sessions-plan").Should().ContainSingle();
    }

    /// <summary>
    /// A session the API refuses to start is told by name; one that could not be asked for says so.
    /// </summary>
    [Fact]
    public void ASessionThatCouldNotStart_IsToldWhy()
    {
        Listing();
        _sessions
            .SetupSequence(client => client.CreateTrainingSessionAsync(It.IsAny<CreateTrainingSessionHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, "The training is not yours."))
            .ThrowsAsync(new HttpRequestException("down"));
        var page = RenderPage();
        page.WaitForAssertion(() => page.FindAll(".th-sessions-none").Should().ContainSingle());

        page.Find(".th-sessions-plan").Click();
        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be("The training is not yours."));
        page.Find(".th-sessions-plan").Click();

        page.WaitForAssertion(() => Shown().Should().Contain(snackbar =>
            snackbar.Message == "The session could not be created. Try again in a moment."));
    }

    /// <summary>A second page is asked for when the trainer turns to it.</summary>
    [Fact]
    public void TurningThePage_AsksForIt()
    {
        _sessions
            .Setup(client => client.GetTrainingSessionsByTrainingAsync(TrainingId, It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(new PagedHttpResponseOfTrainingSessionHttpResponse
            {
                Items = [TrainingSessionSamples.Draft(TrainingId)],
                Page = 1,
                TotalCount = 21,
                TotalPages = 2
            });
        var page = RenderPage();
        page.WaitForAssertion(() => page.FindAll(".mud-pagination").Should().ContainSingle());

        page.FindAll(".mud-pagination button").Single(button => button.TextContent.Trim() == "2").Click();

        page.WaitForAssertion(() => _sessions.Verify(client => client.GetTrainingSessionsByTrainingAsync(TrainingId, 2, null)));
    }

    private IRenderedComponent<TrainingSessions> RenderPage() =>
        Render<TrainingSessions>(parameters => parameters.Add(page => page.TrainingId, TrainingId));

    private void Listing(params TrainingSessionHttpResponse[] sessions) =>
        _sessions
            .Setup(client => client.GetTrainingSessionsByTrainingAsync(TrainingId, It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(new PagedHttpResponseOfTrainingSessionHttpResponse
            {
                Items = [.. sessions],
                Page = 1,
                TotalCount = sessions.Length,
                TotalPages = 1
            });
}
