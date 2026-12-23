using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>
/// Who enrolled in a session, one page at a time: the name, the seat, the days followed from the
/// other seat and the day of enrollment, in the trainer's words.
/// </summary>
public sealed class SessionParticipantsTests : ComponentTest
{
    private static readonly Guid SessionId = Guid.CreateVersion7();

    private readonly Mock<ITrainingSessionClient> _sessions = new();

    /// <summary>Registers the session client.</summary>
    public SessionParticipantsTests()
    {
        Services.AddSingleton(_sessions.Object);
        Services.AddSingleton(Mock.Of<IEnrollmentAdministrationClient>());
    }

    /// <summary>
    /// Each participant reads by name, seat and day; an account with no name on record still reads
    /// as a participant.
    /// </summary>
    [Fact]
    public void EachParticipant_ReadsByNameSeatAndDay()
    {
        Answering(page: 1, APage(1, totalCount: 2, totalPages: 1,
            AParticipant("Ada", "Lovelace", "Onsite"),
            AParticipant(null, null, "Remote")));

        var roster = Render<SessionParticipants>(parameters => parameters.Add(view => view.TrainingSessionId, SessionId));

        roster.WaitForAssertion(() => roster.FindAll(".th-participant-name").Should().HaveCount(2));
        roster.FindAll(".th-participant-name").Select(cell => cell.TextContent.Trim()).Should().Equal("Ada Lovelace", "A member");
        roster.FindAll(".th-participant-seat").Select(cell => cell.TextContent.Trim()).Should().Equal("On site", "Remote");
        roster.FindAll(".th-participant-enrolled").Should().OnlyContain(cell => cell.TextContent.Contains("2027"));
        roster.Find(".th-participants-count").TextContent.Trim().Should().Be("Enrolled: 2");
        roster.FindAll(".th-participants-pages").Should().BeEmpty();
    }

    /// <summary>
    /// A participant who changed seats sees each occurrence with its own start time,
    /// even when two share a date. An unknown occurrence is left out
    /// rather than written without its date (ADR 0142).
    /// </summary>
    [Fact]
    public void ASeatChangedForADay_IsNamedWithItsDay()
    {
        var first = ADay(new DateTimeOffset(2027, 3, 15, 8, 0, 0, TimeSpan.Zero));
        var second = ADay(new DateTimeOffset(2027, 3, 15, 13, 0, 0, TimeSpan.Zero));
        var ada = AParticipant("Ada", "Lovelace", "Onsite");
        ada.ChangedSeats =
        [
            new ParticipantSeatHttpResponse { TrainingOccurrenceId = second.Id, Seat = "Remote" },
            new ParticipantSeatHttpResponse { TrainingOccurrenceId = Guid.CreateVersion7(), Seat = "Remote" }
        ];
        var grace = AParticipant("Grace", "Hopper", "Remote");
        grace.ChangedSeats =
        [
            new ParticipantSeatHttpResponse { TrainingOccurrenceId = second.Id, Seat = "Onsite" },
            new ParticipantSeatHttpResponse { TrainingOccurrenceId = first.Id, Seat = "Onsite" }
        ];
        Answering(page: 1, APage(1, totalCount: 2, totalPages: 1, ada, grace));

        var roster = Render<SessionParticipants>(parameters => parameters
            .Add(view => view.TrainingSessionId, SessionId)
            .Add(view => view.Occurrences, [second, first]));

        roster.WaitForAssertion(() => roster.FindAll(".th-participant-enrolled-seat").Select(seat => seat.TextContent.Trim())
            .Should().Equal("On site", "Remote"));
        roster.FindAll(".th-participant-day-seat").Select(line => line.TextContent.Trim()).Should().Equal(
            $"Remote on {SessionTimes.Day(second.StartsAt)} at 14:00",
            $"On site on {SessionTimes.Day(first.StartsAt)} at 09:00",
            $"On site on {SessionTimes.Day(second.StartsAt)} at 14:00");
    }

    /// <summary>ENR-65. A moved class a participant declined is named, so the trainer does not expect them.</summary>
    [Fact]
    public void ADeclinedClass_IsNamedWithItsDay()
    {
        var day = ADay(new DateTimeOffset(2027, 3, 15, 13, 0, 0, TimeSpan.Zero));
        var ada = AParticipant("Ada", "Lovelace", "Onsite");
        ada.DeclinedOccurrences = [day.Id, Guid.CreateVersion7()];
        Answering(page: 1, APage(1, totalCount: 2, totalPages: 1, ada, AParticipant("Grace", "Hopper", "Onsite")));

        var roster = Render<SessionParticipants>(parameters => parameters
            .Add(view => view.TrainingSessionId, SessionId)
            .Add(view => view.Occurrences, [day]));

        roster.WaitForAssertion(() => roster.FindAll(".th-participant-day-declined").Should().ContainSingle()
            .Which.TextContent.Trim().Should().Be($"Declined the class of {SessionTimes.Day(day.StartsAt)} at 14:00"));
    }

    /// <summary>A roster longer than a page offers the next one, and reads it when asked.</summary>
    [Fact]
    public async Task ALongRoster_OffersTheNextPage_AndReadsItWhenAsked()
    {
        Answering(page: 1, APage(1, totalCount: 21, totalPages: 2, AParticipant("Ada", "Lovelace", "Onsite")));
        Answering(page: 2, APage(2, totalCount: 21, totalPages: 2, AParticipant("Grace", "Hopper", "Remote")));
        var roster = Render<SessionParticipants>(parameters => parameters.Add(view => view.TrainingSessionId, SessionId));
        roster.WaitForAssertion(() => roster.FindAll(".th-participants-pages").Should().ContainSingle());

        await roster.InvokeAsync(() => roster.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));

        roster.WaitForAssertion(() => roster.Find(".th-participant-name").TextContent.Trim().Should().Be("Grace Hopper"));
    }

    /// <summary>A session nobody enrolled in says so rather than showing an empty table.</summary>
    [Fact]
    public void NobodyEnrolled_SaysSo()
    {
        Answering(page: 1, APage(1, totalCount: 0, totalPages: 0));

        var roster = Render<SessionParticipants>(parameters => parameters.Add(view => view.TrainingSessionId, SessionId));

        roster.WaitForAssertion(() => roster.Find(".th-participants-empty").TextContent.Trim().Should().Be("No one is currently enrolled."));
        roster.FindAll(".th-participants").Should().BeEmpty();
    }

    /// <summary>A roster that could not be read says so in one sentence.</summary>
    [Fact]
    public void AnUnreadableRoster_SaysSo()
    {
        _sessions
            .Setup(client => client.GetTrainingSessionParticipantsAsync(SessionId, 1, It.IsAny<int?>()))
            .ThrowsAsync(new HttpRequestException("down"));

        var roster = Render<SessionParticipants>(parameters => parameters.Add(view => view.TrainingSessionId, SessionId));

        roster.WaitForAssertion(() => roster.Find(".th-participants-failed").TextContent.Trim()
            .Should().Be("The participants could not be loaded. Try again in a moment."));
    }

    /// <summary>A pending response cannot put another session's participants or actions on screen.</summary>
    [Fact]
    public async Task AnEarlierRosterArrivingLastCannotReplaceTheCurrentOne()
    {
        var pending = new TaskCompletionSource<PagedHttpResponseOfSessionParticipantHttpResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _sessions.Setup(client => client.GetTrainingSessionParticipantsAsync(SessionId, 1, 20)).Returns(pending.Task);
        var next = Guid.CreateVersion7();
        _sessions.Setup(client => client.GetTrainingSessionParticipantsAsync(next, 1, 20)).ReturnsAsync(APage(1, 0, 0));
        var roster = Render<SessionParticipants>(parameters => parameters.Add(view => view.TrainingSessionId, SessionId));
        roster.FindAll(".th-participants-loading").Should().ContainSingle();

        roster.Render(parameters => parameters.Add(view => view.TrainingSessionId, next));
        roster.WaitForAssertion(() => roster.FindAll(".th-participants-empty").Should().ContainSingle());
        var renderCount = roster.RenderCount;
        await roster.InvokeAsync(() => pending.SetResult(APage(1, 1, 1, EligibleParticipant())));
        roster.WaitForState(() => roster.RenderCount > renderCount);

        roster.FindAll(".th-participant-name, .th-participant-refuse").Should().BeEmpty();
    }

    /// <summary>Suspension prevents a refusal even before the deadline. The server closes the window at the first start.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void SuspensionOrTheFirstStartLeavesTheRosterReadOnly(bool suspended, bool canRefuse)
    {
        var participant = EligibleParticipant();
        participant.CanRefuse = canRefuse;
        Answering(1, APage(1, 1, 1, participant));

        var roster = Render<SessionParticipants>(parameters => parameters
            .Add(view => view.TrainingSessionId, SessionId)
            .Add(view => view.ReadOnly, suspended));

        roster.Find(".th-participant-name").TextContent.Should().Contain("Ada Lovelace");
        roster.FindAll(".th-participant-refuse").Should().BeEmpty();
    }

    /// <summary>The trainer sees who, when, the full consequences and the shared motives before deciding.</summary>
    [Fact]
    public async Task KeepingTheEnrollmentSendsNothing()
    {
        Answering(1, APage(1, 1, 1, EligibleParticipant()));
        var first = ADay(new DateTimeOffset(2027, 3, 15, 23, 30, 0, TimeSpan.Zero));
        var roster = Render<SessionParticipants>(parameters => parameters
            .Add(view => view.TrainingSessionId, SessionId)
            .Add(view => view.Occurrences, [ADay(first.StartsAt.AddDays(1)), first]));
        roster.Find(".th-participant-refuse").GetAttribute("aria-label").Should().Be("Refuse enrollment for Ada Lovelace?");

        var dialog = await OpenAsync(roster);

        dialog.Markup.Should().Contain("Refuse enrollment for Ada Lovelace?");
        dialog.Find(".th-day").TextContent.Should().Contain(SessionTimes.Day(first.StartsAt));
        dialog.Find(".th-refusal-consequences").TextContent.Should().Contain("final").And.Contain("Any price they agreed to is owed back");
        dialog.Find(".th-refusal-privacy").TextContent.Should().Contain("Trainers can read");
        dialog.FindComponents<MudSelectItem<string>>().Select(item => item.Instance.Value).Should().Equal(
            "NotActive", "NotProactive", "DisturbsOthers", "ArrivesLate", "RepeatedAbsences", "DisrespectfulBehavior", "Other");
        dialog.Find(".th-refusal-confirm").HasAttribute("disabled").Should().BeTrue();
        dialog.Find(".th-refusal-keep").Click();

        roster.WaitForAssertion(() => roster.Find(".th-participant-refuse").HasAttribute("disabled").Should().BeFalse());
        _sessions.Verify(client => client.RefuseEnrollmentAsync(It.IsAny<Guid>(), It.IsAny<Guid>(),
            It.IsAny<RefuseEnrollmentHttpRequest>()), Times.Never);
        _sessions.Verify(client => client.GetTrainingSessionParticipantsAsync(SessionId, 1, 20), Times.Once);
    }

    /// <summary>
    /// The refusal is open until the first class that has a date. A former slot is no deadline, and
    /// with every class awaiting a new date the dialog names none (ENR-35, #386).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThePostponedClass_IsNotShownAsTheDeadlineOfARefusal(bool everyClass)
    {
        Answering(1, APage(1, 1, 1, EligibleParticipant()));
        var former = ADay(new DateTimeOffset(2027, 3, 15, 8, 0, 0, TimeSpan.Zero));
        former.Postponed = true;
        var next = ADay(former.StartsAt.AddDays(7));
        next.Postponed = everyClass;
        var roster = Render<SessionParticipants>(parameters => parameters
            .Add(view => view.TrainingSessionId, SessionId)
            .Add(view => view.Occurrences, [former, next]));

        var dialog = await OpenAsync(roster);

        dialog.FindAll(".th-day").Should().HaveCount(everyClass ? 0 : 1);
        dialog.Markup.Should().NotContain(SessionTimes.Day(former.StartsAt));
        dialog.Markup.Contains(SessionTimes.Day(next.StartsAt), StringComparison.Ordinal).Should().Be(!everyClass);
    }

    /// <summary>Other requires one to five hundred characters after trimming. The next read restores the last remaining page.</summary>
    [Fact]
    public async Task RefusalReleasesTheLastSeatOnAPageAndRefreshesTheSession()
    {
        var participant = EligibleParticipant();
        var remaining = AParticipant("Grace", "Hopper", "Remote");
        _sessions.SetupSequence(client => client.GetTrainingSessionParticipantsAsync(SessionId, 1, 20))
            .ReturnsAsync(APage(1, 21, 2, remaining))
            .ReturnsAsync(APage(1, 20, 1, remaining));
        _sessions.SetupSequence(client => client.GetTrainingSessionParticipantsAsync(SessionId, 2, 20))
            .ReturnsAsync(APage(2, 21, 2, participant))
            .ReturnsAsync(APage(2, 20, 1));
        var changed = 0;
        var roster = Render<SessionParticipants>(parameters => parameters
            .Add(view => view.TrainingSessionId, SessionId)
            .Add(view => view.Changed, () => changed++));
        await roster.InvokeAsync(() => roster.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));

        var dialog = await OpenAsync(roster);
        await ChooseAsync(dialog, "Other");
        dialog.Find(".th-refusal-confirm").HasAttribute("disabled").Should().BeTrue();
        await ExplainAsync(dialog, "   ");
        dialog.Find(".th-refusal-confirm").HasAttribute("disabled").Should().BeTrue();
        await ExplainAsync(dialog, " x ");
        dialog.Find(".th-refusal-confirm").HasAttribute("disabled").Should().BeFalse();
        var note = new string('x', 500);
        await ExplainAsync(dialog, note + "x");
        dialog.Find(".th-refusal-confirm").HasAttribute("disabled").Should().BeTrue();
        await ExplainAsync(dialog, " " + note + " ");
        dialog.Find(".th-refusal-confirm").HasAttribute("disabled").Should().BeFalse();
        dialog.Find(".th-refusal-confirm").Click();

        roster.WaitForAssertion(() => roster.Find(".th-participants-count").TextContent.Trim().Should().Be("Enrolled: 20"));
        roster.Find(".th-participant-name").TextContent.Should().Contain("Grace Hopper");
        roster.FindAll(".th-participants-pages").Should().BeEmpty();
        changed.Should().Be(1);
        Shown().Should().Contain(message => message.Message == "You refused the enrollment for Ada Lovelace.");
        _sessions.Verify(client => client.RefuseEnrollmentAsync(SessionId, participant.EnrollmentId,
            It.Is<RefuseEnrollmentHttpRequest>(body => body.Motive == "Other" && body.Explanation == note)), Times.Once);
    }

    /// <summary>A dialog can outlive the refusal window. Only the server determines whether the first day has begun.</summary>
    [Fact]
    public async Task AStaleRefusalShowsTheDeadlineAndRefreshesTheRoster()
    {
        var participant = EligibleParticipant();
        var closed = AParticipant("Ada", "Lovelace", "Onsite");
        closed.EnrollmentId = participant.EnrollmentId;
        _sessions.SetupSequence(client => client.GetTrainingSessionParticipantsAsync(SessionId, 1, 20))
            .ReturnsAsync(APage(1, 1, 1, participant))
            .ReturnsAsync(APage(1, 1, 1, closed));
        _sessions.Setup(client => client.RefuseEnrollmentAsync(SessionId, participant.EnrollmentId,
            It.IsAny<RefuseEnrollmentHttpRequest>())).ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, "The session has started."));
        var roster = Render<SessionParticipants>(parameters => parameters.Add(view => view.TrainingSessionId, SessionId));

        var dialog = await OpenAsync(roster);
        await ChooseAsync(dialog, "Other");
        await ExplainAsync(dialog, "Private observation");
        await ChooseAsync(dialog, "ArrivesLate");
        dialog.FindAll(".th-refusal-explanation").Should().BeEmpty();
        dialog.Find(".th-refusal-confirm").Click();

        roster.WaitForAssertion(() => roster.Find(".th-refusal-failed").TextContent.Should().Contain("The session has started."));
        roster.FindAll(".th-participant-refuse").Should().BeEmpty();
        roster.Find(".th-participant-name").TextContent.Should().Contain("Ada Lovelace");
        Shown().Should().BeEmpty();
        _sessions.Verify(client => client.RefuseEnrollmentAsync(SessionId, participant.EnrollmentId,
            It.Is<RefuseEnrollmentHttpRequest>(body => body.Motive == "ArrivesLate" && body.Explanation == null)), Times.Once);
    }

    /// <summary>A pending refusal belongs to its original session. A late reply cannot name someone on the next roster.</summary>
    [Fact]
    public async Task LeavingTheRosterWhileSavingSuppressesTheOldConfirmation()
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var participant = EligibleParticipant();
        Answering(1, APage(1, 1, 1, participant));
        _sessions.Setup(client => client.RefuseEnrollmentAsync(SessionId, participant.EnrollmentId,
            It.IsAny<RefuseEnrollmentHttpRequest>())).Returns(pending.Task);
        var next = Guid.CreateVersion7();
        var remaining = AParticipant("Grace", "Hopper", "Remote");
        remaining.CanRefuse = true;
        _sessions.Setup(client => client.GetTrainingSessionParticipantsAsync(next, 1, 20))
            .ReturnsAsync(APage(1, 1, 1, remaining));
        var changed = 0;
        var roster = Render<SessionParticipants>(parameters => parameters
            .Add(view => view.TrainingSessionId, SessionId)
            .Add(view => view.Changed, () => changed++));
        var dialog = await OpenAsync(roster);
        await ChooseAsync(dialog, "ArrivesLate");
        dialog.Find(".th-refusal-confirm").Click();
        roster.WaitForAssertion(() => _sessions.Verify(client => client.RefuseEnrollmentAsync(
            SessionId, participant.EnrollmentId, It.IsAny<RefuseEnrollmentHttpRequest>()), Times.Once));

        roster.Render(parameters => parameters.Add(view => view.TrainingSessionId, next));
        roster.WaitForAssertion(() => roster.Find(".th-participant-name").TextContent.Should().Contain("Grace Hopper"));
        roster.Find(".th-participant-refuse").HasAttribute("disabled").Should().BeFalse();
        var renderCount = roster.RenderCount;
        await roster.InvokeAsync(pending.SetResult);
        roster.WaitForState(() => roster.RenderCount > renderCount);

        Shown().Should().BeEmpty();
        changed.Should().Be(0);
        roster.Markup.Should().NotContain("Ada Lovelace");
        _sessions.Verify(client => client.GetTrainingSessionParticipantsAsync(next, 1, 20), Times.Once);
    }

    /// <summary>A choice made in a dialog from another roster cannot refuse an enrollment in either session.</summary>
    [Fact]
    public async Task ChangingSessionsWhileChoosingAMotiveInvalidatesTheDialog()
    {
        Answering(1, APage(1, 1, 1, EligibleParticipant()));
        var next = Guid.CreateVersion7();
        _sessions.Setup(client => client.GetTrainingSessionParticipantsAsync(next, 1, 20)).ReturnsAsync(APage(1, 0, 0));
        var roster = Render<SessionParticipants>(parameters => parameters.Add(view => view.TrainingSessionId, SessionId));
        var dialog = await OpenAsync(roster);
        await ChooseAsync(dialog, "Other");
        await ExplainAsync(dialog, "Private observation");

        roster.Render(parameters => parameters.Add(view => view.TrainingSessionId, next));
        roster.WaitForAssertion(() => roster.FindAll(".th-participants-empty").Should().ContainSingle());
        var renderCount = roster.RenderCount;
        dialog.Find(".th-refusal-confirm").Click();
        roster.WaitForState(() => roster.RenderCount > renderCount);

        _sessions.Verify(client => client.RefuseEnrollmentAsync(It.IsAny<Guid>(), It.IsAny<Guid>(),
            It.IsAny<RefuseEnrollmentHttpRequest>()), Times.Never);
        roster.Markup.Should().NotContain("Private observation");
        Shown().Should().BeEmpty();
    }

    /// <summary>A suspension that took effect after opening the tab also disables further attempts.</summary>
    [Fact]
    public async Task ANewSuspensionClosesTheActionAndRefreshesTheStanding()
    {
        var participant = EligibleParticipant();
        Answering(1, APage(1, 1, 1, participant));
        Standing.Setup(source => source.RefreshAsync()).ReturnsAsync(new TrainerStanding(true, "Private reason"));
        _sessions.Setup(client => client.RefuseEnrollmentAsync(SessionId, participant.EnrollmentId,
            It.IsAny<RefuseEnrollmentHttpRequest>())).ThrowsAsync(ApiExceptions.Bare(403));
        var roster = Render<SessionParticipants>(parameters => parameters.Add(view => view.TrainingSessionId, SessionId));

        var dialog = await OpenAsync(roster);
        await ChooseAsync(dialog, "NotProactive");
        dialog.Find(".th-refusal-confirm").Click();

        roster.WaitForAssertion(() => roster.Find(".th-refusal-failed").TextContent.Should().Contain("Suspended accounts"));
        roster.FindAll(".th-participant-refuse").Should().BeEmpty();
        roster.Markup.Should().NotContain("Private reason");
        Standing.Verify(source => source.RefreshAsync(), Times.Once);
    }

    /// <summary>A lost reply and a failed refresh leave no stale actions. Retry reads the roster without resending the refusal.</summary>
    [Fact]
    public async Task AnOutageOffersAReadOnlyRetry()
    {
        var participant = EligibleParticipant();
        _sessions.SetupSequence(client => client.GetTrainingSessionParticipantsAsync(SessionId, 1, 20))
            .ReturnsAsync(APage(1, 1, 1, participant))
            .ThrowsAsync(ApiExceptions.Unreachable())
            .ReturnsAsync(APage(1, 0, 0));
        _sessions.Setup(client => client.RefuseEnrollmentAsync(SessionId, participant.EnrollmentId,
            It.IsAny<RefuseEnrollmentHttpRequest>())).ThrowsAsync(new HttpRequestException("Private response"));
        var roster = Render<SessionParticipants>(parameters => parameters.Add(view => view.TrainingSessionId, SessionId));

        var dialog = await OpenAsync(roster);
        await ChooseAsync(dialog, "RepeatedAbsences");
        dialog.Find(".th-refusal-confirm").Click();

        roster.WaitForAssertion(() => roster.FindAll(".th-participants-retry").Should().ContainSingle());
        roster.Find(".th-refusal-failed").TextContent.Should().Contain("Check the participant list");
        roster.FindAll(".th-participant-refuse").Should().BeEmpty();
        roster.Markup.Should().NotContain("Private response");
        roster.Find(".th-participants-retry").Click();
        roster.WaitForAssertion(() => roster.FindAll(".th-participants-empty").Should().ContainSingle());
        _sessions.Verify(client => client.RefuseEnrollmentAsync(SessionId, participant.EnrollmentId,
            It.IsAny<RefuseEnrollmentHttpRequest>()), Times.Once);
    }

    /// <summary>Only immediate grounds are available without reprimands. Canceling keeps the seat.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Exclusion_RequiresExplicitConfirmation(bool confirm)
    {
        var participant = AParticipant("Ada", "Lovelace", "Remote");
        participant.Discipline = new DisciplineCaseHttpResponse
        {
            TrainingSessionId = SessionId,
            EnrollmentId = participant.EnrollmentId,
            StartsAt = new DateTimeOffset(2027, 3, 10, 8, 0, 0, TimeSpan.Zero),
            InProgress = true,
            MinorReprimands = [],
            SeriousReprimands = []
        };
        Answering(1, APage(1, 1, 1, participant));
        var roster = Render<SessionParticipants>(parameters => parameters
            .Add(view => view.TrainingSessionId, SessionId)
            .Add(view => view.TrainingTitle, "Design"));
        var dialog = Render<MudDialogProvider>();
        await roster.InvokeAsync(() => roster.Find(".th-participant-exclude").Click());
        dialog.WaitForAssertion(() => dialog.FindAll(".th-exclusion-confirm").Should().ContainSingle());

        dialog.Markup.Should().Contain("Ada Lovelace").And.Contain("Design");
        dialog.Find(".th-exclusion-meeting").TextContent.Should().Contain("No email or SMS");
        dialog.FindComponents<MudSelectItem<string>>().Select(item => item.Instance.Value).Should().Equal(
            "PhysicalAssault", "DeathThreat", "Harassment", "Theft");
        dialog.Find(".th-exclusion-confirm").HasAttribute("disabled").Should().BeTrue();
        await ChooseAsync(dialog, "Theft");
        dialog.Find(".th-exclusion-confirm").HasAttribute("disabled").Should().BeTrue();
        dialog.Find(".th-exclusion-explanation textarea").Input("Item taken from the room");
        dialog.Find(confirm ? ".th-exclusion-confirm" : ".th-exclusion-keep").Click();

        roster.WaitForAssertion(() => roster.Find(".th-participant-exclude").HasAttribute("disabled").Should().BeFalse());
        _sessions.Verify(client => client.ExcludeEnrollmentAsync(SessionId, participant.EnrollmentId,
            It.Is<ExcludeEnrollmentHttpRequest>(request => request.Motive == "Theft" && request.Explanation == "Item taken from the room")), confirm ? Times.Once() : Times.Never());
    }

    /// <summary>
    /// ENR-52, ENR-105. Before confirming, the trainer reads when the session began, or that new dates
    /// are pending, and never an end.
    /// </summary>
    [Theory]
    [InlineData(true, "Session start: Monday, 15 March 2027 at 09:00 (Brussels time)")]
    [InlineData(false, "New dates pending")]
    public async Task TheExclusionDialog_NamesTheStart_AndNoEnd(bool dated, string expected)
    {
        var participant = AParticipant("Ada", "Lovelace", "Remote");
        participant.Discipline = new DisciplineCaseHttpResponse
        {
            TrainingSessionId = SessionId,
            EnrollmentId = participant.EnrollmentId,
            StartsAt = dated ? new DateTimeOffset(2027, 3, 15, 8, 0, 0, TimeSpan.Zero) : null,
            InProgress = true,
            MinorReprimands = [],
            SeriousReprimands = []
        };
        Answering(1, APage(1, 1, 1, participant));
        var roster = Render<SessionParticipants>(parameters => parameters
            .Add(view => view.TrainingSessionId, SessionId)
            .Add(view => view.TrainingTitle, "Design"));
        var dialog = Render<MudDialogProvider>();
        await roster.InvokeAsync(() => roster.Find(".th-participant-exclude").Click());
        dialog.WaitForAssertion(() => dialog.FindAll(".th-exclusion-confirm").Should().ContainSingle());

        dialog.FindAll(".mud-dialog-content p").Select(line => line.TextContent.Trim()).Should().Contain(expected)
            .And.NotContain(line => line.Contains(" to ", StringComparison.Ordinal) && line.Contains("(Brussels time)", StringComparison.Ordinal));
    }

    private async Task<IRenderedComponent<MudDialogProvider>> OpenAsync(IRenderedComponent<SessionParticipants> roster)
    {
        var dialog = Render<MudDialogProvider>();
        await roster.InvokeAsync(() => roster.Find(".th-participant-refuse").Click());
        dialog.WaitForAssertion(() => dialog.FindAll(".th-refusal-confirm").Should().ContainSingle());
        return dialog;
    }

    private static Task ChooseAsync(IRenderedComponent<MudDialogProvider> dialog, string motive) =>
        dialog.InvokeAsync(() => dialog.FindComponent<MudSelect<string>>().Instance.ValueChanged.InvokeAsync(motive));

    private static Task ExplainAsync(IRenderedComponent<MudDialogProvider> dialog, string explanation) =>
        dialog.InvokeAsync(() => dialog.FindComponent<MudTextField<string>>().Instance.ValueChanged.InvokeAsync(explanation));

    private static SessionParticipantHttpResponse EligibleParticipant()
    {
        var participant = AParticipant("Ada", "Lovelace", "Onsite");
        participant.CanRefuse = true;
        return participant;
    }

    private void Answering(int page, PagedHttpResponseOfSessionParticipantHttpResponse answer) =>
        _sessions.Setup(client => client.GetTrainingSessionParticipantsAsync(SessionId, page, It.IsAny<int?>())).ReturnsAsync(answer);

    private static PagedHttpResponseOfSessionParticipantHttpResponse APage(
        int page, int totalCount, int totalPages, params SessionParticipantHttpResponse[] items) =>
        new()
        {
            Items = [.. items],
            Page = page,
            PageSize = 20,
            TotalCount = totalCount,
            TotalPages = totalPages,
            HasNextPage = page < totalPages,
            HasPreviousPage = page > 1
        };

    private static TrainingOccurrenceHttpResponse ADay(DateTimeOffset startsAt) => new()
    {
        Id = Guid.CreateVersion7(),
        StartsAt = startsAt,
        EndsAt = startsAt.AddHours(3)
    };

    private static SessionParticipantHttpResponse AParticipant(string? firstname, string? lastname, string seat) => new()
    {
        EnrollmentId = Guid.CreateVersion7(),
        Firstname = firstname,
        Lastname = lastname,
        Seat = seat,
        EnrolledAt = new DateTimeOffset(2027, 2, 1, 10, 0, 0, TimeSpan.Zero)
    };
}
