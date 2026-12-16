using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Pages.Sessions;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages.Sessions;

/// <summary>
/// One of the trainer's sessions: where it stands, what moves it on, its days and what it says.
/// </summary>
public sealed class TrainingSessionTests : ComponentTest
{
    private static readonly Guid TrainingId = Guid.CreateVersion7();

    private readonly Mock<ITrainingSessionClient> _sessions = new();
    private readonly Mock<ITrainingClient> _trainings = new();

    /// <summary>Registers the clients, the training answering its title.</summary>
    public TrainingSessionTests()
    {
        Services.AddSingleton(_sessions.Object);
        Services.AddSingleton(_trainings.Object);
        _trainings
            .Setup(client => client.GetTrainingByIdAsync(TrainingId))
            .ReturnsAsync(TrainingSessionSamples.Training(TrainingId, "Domain-Driven Design"));
    }

    /// <summary>A draft offers to publish and to discard, and its days can be moved.</summary>
    [Fact]
    public void ADraft_OffersToPublishAndToDiscard()
    {
        var draft = Reading(TrainingSessionSamples.Draft(TrainingId));

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, draft.Id));

        page.WaitForAssertion(() => page.Find(".th-session-title").TextContent.Trim().Should().Be("Session of Domain-Driven Design"));
        page.Find(".th-session-status").TextContent.Trim().Should().Be("Draft");
        page.FindAll(".th-session-publish").Should().ContainSingle();
        page.FindAll(".th-session-discard").Should().ContainSingle();
        page.FindAll(".th-planning-move").Should().ContainSingle();
    }

    /// <summary>
    /// Publishing a draft that lacks something lists every rule at once, where the tabs can still
    /// be filled, and reads the session again.
    /// </summary>
    [Fact]
    public void PublishingWhatIsNotReady_ListsWhatItNeeds()
    {
        var draft = Reading(TrainingSessionSamples.Draft(TrainingId));
        _sessions
            .Setup(client => client.PublishTrainingSessionAsync(draft.Id))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(
                400, "A session needs a price to be published.", "A session needs an enrollment period to be published."));
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, draft.Id));
        page.WaitForAssertion(() => page.FindAll(".th-session-publish").Should().ContainSingle());

        page.Find(".th-session-publish").Click();

        page.WaitForAssertion(() => page.Find(".th-session-publish-needs").TextContent
            .Should().Contain("A session needs a price to be published.")
            .And.Contain("A session needs an enrollment period to be published."));
        _sessions.Verify(client => client.GetTrainingSessionByIdAsync(draft.Id), Times.Exactly(2));
    }

    /// <summary>
    /// A session somebody enrolled in says its description is frozen, and offers neither to move a
    /// day nor to take it back to a draft.
    /// </summary>
    [Fact]
    public void ASessionSomebodyJoined_IsFrozenHere()
    {
        var published = Reading(TrainingSessionSamples.Published(TrainingId, seatsTaken: 2));

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, published.Id));

        page.WaitForAssertion(() => page.FindAll(".th-session-frozen").Should().ContainSingle());
        page.FindAll(".th-planning-move").Should().BeEmpty();
        page.FindAll(".th-session-unpublish").Should().BeEmpty();
    }

    /// <summary>
    /// Discarding asks first, then discards and returns to the training's sessions.
    /// </summary>
    [Fact]
    public async Task Discarding_AsksFirst_ThenReturnsToTheTrainingsSessions()
    {
        var draft = Reading(TrainingSessionSamples.Draft(TrainingId));
        var dialogs = Render<MudDialogProvider>();
        var navigation = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, draft.Id));
        page.WaitForAssertion(() => page.FindAll(".th-session-discard").Should().ContainSingle());

        await page.InvokeAsync(() => page.Find(".th-session-discard").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Discard this draft?"));
        dialogs.FindAll("button").Last(button => button.TextContent.Trim() == "Discard the draft").Click();

        page.WaitForAssertion(() => navigation.Uri.Should().Be($"http://localhost/trainings/{TrainingId}/sessions"));
        _sessions.Verify(client => client.DiscardTrainingSessionAsync(draft.Id), Times.Once);
    }

    /// <summary>Publishing a ready draft says so and reads the session again.</summary>
    [Fact]
    public void PublishingAReadyDraft_SaysSo()
    {
        var draft = Reading(TrainingSessionSamples.Draft(TrainingId));
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, draft.Id));
        page.WaitForAssertion(() => page.FindAll(".th-session-publish").Should().ContainSingle());

        page.Find(".th-session-publish").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("Session published. Members can now enroll."));
        page.FindAll(".th-session-publish-needs").Should().BeEmpty();
        _sessions.Verify(client => client.GetTrainingSessionByIdAsync(draft.Id), Times.Exactly(2));
    }

    /// <summary>
    /// A conflict on publishing — another request published it first — is told, not listed as
    /// something the session lacks.
    /// </summary>
    [Fact]
    public void AConflictOnPublishing_IsToldNotListed()
    {
        var draft = Reading(TrainingSessionSamples.Draft(TrainingId));
        _sessions
            .Setup(client => client.PublishTrainingSessionAsync(draft.Id))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(409, "This session is already published."));
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, draft.Id));
        page.WaitForAssertion(() => page.FindAll(".th-session-publish").Should().ContainSingle());

        page.Find(".th-session-publish").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("This session is already published."));
        page.FindAll(".th-session-publish-needs").Should().BeEmpty();
    }

    /// <summary>A published session nobody joined is taken back to a draft.</summary>
    [Fact]
    public void APublishedSessionNobodyJoined_IsTakenBackToADraft()
    {
        var published = Reading(TrainingSessionSamples.Published(TrainingId));
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, published.Id));
        page.WaitForAssertion(() => page.FindAll(".th-session-unpublish").Should().ContainSingle());

        page.Find(".th-session-unpublish").Click();

        page.WaitForAssertion(() => _sessions.Verify(client => client.UnpublishTrainingSessionAsync(published.Id), Times.Once));
        page.WaitForAssertion(() => Shown().Should().Contain(snackbar => snackbar.Message == "Session taken back to draft."));
    }

    /// <summary>A canceled session says it no longer changes, and offers nothing to do.</summary>
    [Fact]
    public void ACanceledSession_SaysItNoLongerChanges()
    {
        var canceled = TrainingSessionSamples.Published(TrainingId);
        canceled.Status = "Canceled";
        Reading(canceled);

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, canceled.Id));

        page.WaitForAssertion(() => page.FindAll(".th-session-canceled").Should().ContainSingle());
        page.Find(".th-session-status").TextContent.Trim().Should().Be("Canceled");
        page.FindAll(".th-session-publish, .th-session-unpublish, .th-session-discard, .th-planning-add").Should().BeEmpty();
    }

    /// <summary>A session that could not be read says so, apart from one that does not exist.</summary>
    [Fact]
    public void AnUnreadableSession_SaysSo()
    {
        var sessionId = Guid.CreateVersion7();
        _sessions.Setup(client => client.GetTrainingSessionByIdAsync(sessionId)).ThrowsAsync(new HttpRequestException("down"));

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, sessionId));

        page.WaitForAssertion(() => page.Find(".th-session-missing").TextContent.Trim()
            .Should().Be("The session could not be loaded. Try again in a moment."));
    }

    /// <summary>A session that is not the caller's is not found.</summary>
    [Fact]
    public void SomebodyElsesSession_IsNotFound()
    {
        var sessionId = Guid.CreateVersion7();
        _sessions
            .Setup(client => client.GetTrainingSessionByIdAsync(sessionId))
            .ThrowsAsync(new ApiException("not found", 404, null, new Dictionary<string, IEnumerable<string>>(), null));

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, sessionId));

        page.WaitForAssertion(() => page.Find(".th-session-missing").TextContent.Trim()
            .Should().Be("This session does not exist, or is not yours."));
    }

    private TrainingSessionHttpResponse Reading(TrainingSessionHttpResponse session)
    {
        _sessions.Setup(client => client.GetTrainingSessionByIdAsync(session.Id)).ReturnsAsync(TrainingSessionSamples.Read(session));

        return session;
    }
}
