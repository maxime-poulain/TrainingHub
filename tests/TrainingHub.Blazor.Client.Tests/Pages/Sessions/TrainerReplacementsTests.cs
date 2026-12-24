using System.Globalization;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Administration;
using TrainingHub.Blazor.Client.Pages.Sessions;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages.Sessions;

/// <summary>One invitation receives one explicit answer for the whole selection.</summary>
public sealed class TrainerReplacementsTests : ComponentTest
{
    private readonly Mock<ITrainerReplacementClient> _trainer = new();
    private readonly Mock<ITrainerReplacementAdministrationClient> _admin = new();
    private readonly Guid _sessionId = Guid.CreateVersion7();
    private readonly Guid _invitationId = Guid.CreateVersion7();

    /// <summary>Register both generated clients.</summary>
    public TrainerReplacementsTests()
    {
        Services.AddSingleton(_trainer.Object);
        Services.AddSingleton(_admin.Object);
    }

    /// <summary>The invited trainer sees a single pair of controls for two classes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OneAnswer_CoversAllSelectedClasses(bool accept)
    {
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(Duties(false));
        var page = Render<TrainerReplacements>();

        page.FindAll(".th-replacement-accept").Should().ContainSingle();
        page.FindAll(".th-replacement-decline").Should().ContainSingle();
        page.Find(accept ? ".th-replacement-accept" : ".th-replacement-decline").Click();

        _trainer.Verify(client => client.AnswerTrainerReplacementAsync(It.Is<ReplacementAnswerHttpRequest>(
            answer => answer.TrainingSessionId == _sessionId && answer.InvitationId == _invitationId && answer.Accept == accept)),
            Times.Once());
        _admin.VerifyNoOtherCalls();
    }

    /// <summary>A replacement who cannot move a class to a booked room can still decline.</summary>
    [Fact]
    public void ABookedRoom_LeavesTheInvitationOpenWithTheRefusal()
    {
        var duties = Duties(false);
        var slot = duties.Items.Single().Slots.First();
        slot.ProposedStart = slot.StartsAt.AddHours(1);
        slot.ProposedEnd = slot.EndsAt.AddHours(1);
        duties.Items.Single().Slots = [slot];
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(duties);
        _trainer.Setup(client => client.AnswerTrainerReplacementAsync(
                It.Is<ReplacementAnswerHttpRequest>(answer => answer.Accept == true)))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, ApiExceptions.RoomUnavailable));
        var page = Render<TrainerReplacements>();

        page.Find(".th-replacement-accept").Click();

        page.WaitForAssertion(() => page.Find(".th-replacement-refusal").TextContent.Trim().Should().Be(ApiExceptions.RoomUnavailable));
        Shown().Should().BeEmpty();

        page.Find(".th-replacement-decline").Click();
        page.WaitForAssertion(() => page.FindAll(".th-replacement-refusal").Should().BeEmpty());
        _trainer.Verify(client => client.AnswerTrainerReplacementAsync(
            It.Is<ReplacementAnswerHttpRequest>(answer => answer.Accept == false)), Times.Once());
    }

    /// <summary>Administration can flag both appointments without consent on behalf of a colleague.</summary>
    [Fact]
    public void Administration_ReportsAbsenceWithoutImpersonation()
    {
        _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(Duties(true));
        var page = Render<ReplacementAdministration>();
        page.FindAll(".th-replacement-accept").Should().BeEmpty();

        page.Find(".th-replacement-all").Click();
        page.Find(".th-replacement-report").Click();

        _admin.Verify(client => client.ProposeTrainerReplacementForAdministrationAsync(It.Is<ReplacementProposalHttpRequest>(
            proposal => proposal.TrainingSessionId == _sessionId && proposal.CandidateId == null && proposal.OccurrenceIds.Count == 2)),
            Times.Once());
        _trainer.VerifyNoOtherCalls();
    }

    /// <summary>
    /// SES-36. The trainer and the administration take back the absence of the class they read, through their
    /// own endpoint. Only a class the server offers has the action, and a refusal is explained.
    /// </summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AReportedAbsence_IsTakenBack(bool administration, bool refused)
    {
        var duties = Duties(true);
        var slot = duties.Items.Single().Slots.Last();
        slot.NeedsReplacement = true;
        slot.CanTakeBack = true;
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(duties);
        _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(duties);
        if (refused)
        {
            _trainer.Setup(client => client.TakeBackAbsenceAsync(It.IsAny<OwnClassHttpRequest>()))
                .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, "This class has begun."));
        }

        IRenderedComponent<IComponent> page = administration ? Render<ReplacementAdministration>() : Render<TrainerReplacements>();
        page.FindAll(".th-take-back").Should().ContainSingle().Which.Click();

        _trainer.Verify(client => client.TakeBackAbsenceAsync(It.Is<OwnClassHttpRequest>(request => Names(request, slot))),
            administration ? Times.Never() : Times.Once());
        _admin.Verify(client => client.TakeBackAbsenceForAdministrationAsync(It.Is<OwnClassHttpRequest>(request => Names(request, slot))),
            administration ? Times.Once() : Times.Never());
        Shown().Select(snack => snack.Message).Should().Equal(refused ? "This class has begun." : "Your decision has been recorded.");
    }

    /// <summary>SES-37. The trainer who asks for a class back reads that it stays their colleague's until they agree.</summary>
    [Fact]
    public void AClassAColleagueTeaches_IsAskedBack()
    {
        var duties = Duties(true);
        var slot = duties.Items.Single().Slots.First();
        slot.CanRequestReturn = true;
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(duties);
        var page = Render<TrainerReplacements>();

        page.FindAll(".th-request-return").Should().ContainSingle().Which.Click();

        _trainer.Verify(client => client.RequestClassReturnAsync(It.Is<OwnClassHttpRequest>(request => Names(request, slot))), Times.Once());
        page.FindAll(".th-take-back").Should().BeEmpty();
        Shown().Select(snack => snack.Message).Should().Equal("Your colleague has been asked. They keep the class unless they agree before it starts.");
    }

    /// <summary>SES-37. The colleague reads what is asked and what silence means, in their language, before giving the class back or keeping it.</summary>
    [Theory]
    [InlineData("en", "you keep it", "Give the class back", "Keep the class")]
    [InlineData("fr", "vous le gardez", "Rendre le cours", "Garder le cours")]
    [InlineData("ru", "остаётся за вами", "Вернуть занятие", "Оставить занятие за собой")]
    public void TheColleague_ReadsWhatSilenceMeans(string culture, string silence, string giveBack, string keep)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var duties = Duties(false);
            duties.Items.Single().Slots = [duties.Items.Single().Slots.First()];
            duties.Items.Single().Slots.Single().AskedBack = true;
            _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(duties);

            var page = Render<TrainerReplacements>();

            page.Markup.Should().Contain(silence);
            page.Find(".th-replacement-accept").TextContent.Trim().Should().Be(giveBack);
            page.Find(".th-replacement-decline").TextContent.Trim().Should().Be(keep);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// The colleague who can no longer teach a class says so after reading what follows, in their language and
    /// without giving a reason. Backing out sends nothing.
    /// </summary>
    [Theory]
    [InlineData("en", true, "I can no longer teach this class", "Give up this class?", "You do not need to give a reason.", "Its trainer will be told.")]
    [InlineData("en", false, "I can no longer teach this class", "Give up this class?", "You do not need to give a reason.", null)]
    [InlineData("fr", true, "Je ne peux plus assurer ce cours", "Renoncer à ce cours ?", "Vous n’avez pas à donner de raison.", "Son formateur sera prévenu.")]
    [InlineData("ru", true, "Я больше не могу провести это занятие", "Отказаться от этого занятия?", "Причину указывать не нужно.", "Его преподаватель получит уведомление.")]
    public async Task AColleague_GivesUpOneClass_OnceTheyConfirm(
        string culture, bool confirm, string giveUp, string title, string noReason, string? told)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var duties = Held(colleague: true);
            var session = duties.Items.Single();
            var (kept, givenUp) = (session.Slots.First(), session.Slots.Last());
            _trainer.SetupSequence(client => client.GetReplacementSessionsAsync(1, 10))
                .ReturnsAsync(duties)
                .ReturnsAsync(Only(kept));
            var dialogs = Render<MudDialogProvider>();
            var page = Render<TrainerReplacements>();
            page.FindAll(".th-give-up").Select(button => button.TextContent.Trim()).Should().Equal(giveUp, giveUp);

            await page.InvokeAsync(() => page.FindAll(".th-give-up")[1].Click());
            dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain(title).And.Contain(noReason)
                .And.Contain(SessionTimes.Day(givenUp.StartsAt)).And.Contain(SessionTimes.Time(givenUp.StartsAt)));
            dialogs.FindAll("input, textarea").Should().BeEmpty("a reason could be medical");
            await dialogs.InvokeAsync(() => dialogs.FindAll(".mud-dialog-actions button")
                .Single(button => button.TextContent.Trim() == giveUp == confirm).Click());

            page.WaitForAssertion(() => page.FindAll(".th-give-up").Should().HaveCount(confirm ? 1 : 2));
            _trainer.Verify(client => client.GiveUpClassAsync(It.Is<OwnClassHttpRequest>(request => Names(request, givenUp))),
                confirm ? Times.Once() : Times.Never());
            _trainer.Verify(client => client.GiveUpClassAsync(It.IsAny<OwnClassHttpRequest>()), confirm ? Times.Once() : Times.Never());
            Shown().Select(snack => snack.Message).Should().HaveCount(confirm ? 1 : 0)
                .And.AllSatisfy(message => message.Should().EndWith(told));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// A page read before the class began, moved or left the colleague says so and shows the class as it now is.
    /// </summary>
    [Theory]
    [InlineData(400, "This class has begun. Its trainer can no longer change.")]
    [InlineData(404, "Your calendar changed. Review the updated dates before trying again.")]
    [InlineData(409, "Your calendar changed. Review the updated dates before trying again.")]
    public async Task AClassGivenUpTooLate_IsReadAgainWithTheReason(int status, string message)
    {
        var after = Held(colleague: true);
        foreach (var slot in after.Items.Single().Slots)
        {
            slot.CanGiveUp = false;
        }

        _trainer.SetupSequence(client => client.GetReplacementSessionsAsync(1, 10))
            .ReturnsAsync(Held(colleague: true))
            .ReturnsAsync(after);
        _trainer.Setup(client => client.GiveUpClassAsync(It.IsAny<OwnClassHttpRequest>()))
            .ThrowsAsync(status == 400 ? ApiExceptions.ClassHasBegun() : ApiExceptions.Refused(status, "Changed."));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<TrainerReplacements>();

        await GiveUpFirstClassAsync(page, dialogs);

        page.WaitForAssertion(() => page.FindAll(".th-give-up").Should().BeEmpty());
        Shown().Select(snack => snack.Message).Should().Equal(message);
    }

    /// <summary>
    /// While the trainer asks for the class back, the colleague can still say they can no longer teach it. The two
    /// actions stand apart, and no two buttons say the same.
    /// </summary>
    [Fact]
    public async Task GivingUp_IsNotMistakenForGivingBack()
    {
        var duties = Held(colleague: true);
        var slot = duties.Items.Single().Slots.First();
        slot.AskedBack = true;
        slot.InvitationId = _invitationId;
        slot.ExpiresAt = slot.StartsAt;
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(Only(slot));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<TrainerReplacements>();

        page.Find($"#occurrence-{slot.OccurrenceId}").QuerySelectorAll(".th-give-up").Should().ContainSingle();
        page.Find($"#occurrence-{slot.OccurrenceId}").QuerySelectorAll(".th-replacement-accept, .th-replacement-decline").Should().BeEmpty();
        page.FindAll("button").Select(button => button.TextContent.Trim()).Should().Equal(
            "I can no longer teach this class", "Give the class back", "Keep the class");

        await page.InvokeAsync(() => page.Find(".th-give-up").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog-actions button").Select(button => button.TextContent.Trim())
            .Should().BeEquivalentTo("Cancel", "I can no longer teach this class"));
        await dialogs.InvokeAsync(() => dialogs.FindAll(".mud-dialog-actions button")
            .Single(button => button.TextContent.Trim() != "Cancel").Click());

        _trainer.Verify(client => client.GiveUpClassAsync(It.Is<OwnClassHttpRequest>(request => Names(request, slot))), Times.Once());
        _trainer.Verify(client => client.AnswerTrainerReplacementAsync(It.IsAny<ReplacementAnswerHttpRequest>()), Times.Never());
    }

    /// <summary>A suspended colleague reads the action and cannot use it.</summary>
    [Fact]
    public void ASuspendedColleague_CannotGiveAClassUp()
    {
        Standing.Setup(source => source.GetAsync()).ReturnsAsync(new TrainerStanding(true, "Reason"));
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(Held(colleague: true));

        var page = Render<TrainerReplacements>();

        page.FindAll(".th-give-up").Should().HaveCount(2).And.AllSatisfy(button => button.HasAttribute("disabled").Should().BeTrue());
    }

    /// <summary>
    /// Giving up the only class of the last page shows the classes left on the page before it, instead of saying
    /// that there are none.
    /// </summary>
    [Fact]
    public async Task TheOnlyClassOfTheLastPage_LeavesThePageBeforeIt()
    {
        var first = Held(colleague: true);
        first.TotalPages = 2;
        var last = Held(colleague: true);
        last.Page = last.TotalPages = 2;
        _trainer.SetupSequence(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(first).ReturnsAsync(Held(colleague: true));
        _trainer.SetupSequence(client => client.GetReplacementSessionsAsync(2, 10)).ReturnsAsync(last)
            .ReturnsAsync(new PagedHttpResponseOfReplacementSessionHttpResponse { Page = 2, TotalPages = 1, Items = [] });
        var dialogs = Render<MudDialogProvider>();
        var page = Render<TrainerReplacements>();
        await page.InvokeAsync(() => page.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));

        await GiveUpFirstClassAsync(page, dialogs);

        page.WaitForAssertion(() => page.FindAll(".th-give-up").Should().HaveCount(2));
        page.Markup.Should().NotContain("No classes or invitations.");
    }

    /// <summary>
    /// The trainer and the administration read that a colleague teaches a class, and can neither select it nor
    /// take it along with the others.
    /// </summary>
    [Theory]
    [InlineData(false, "en", "A colleague agreed to teach this class")]
    [InlineData(true, "en", "A colleague agreed to teach this class")]
    [InlineData(false, "fr", "Un collègue a accepté d’assurer ce cours")]
    [InlineData(false, "ru", "Это занятие согласился провести коллега")]
    public void AClassAColleagueTeaches_IsNotOfferedToAnother(bool administration, string culture, string held)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var duties = Held(colleague: false);
            var free = duties.Items.Single().Slots.Last();
            _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(duties);
            _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(duties);
            IRenderedComponent<IComponent> page = administration ? Render<ReplacementAdministration>() : Render<TrainerReplacements>();

            page.FindAll(".th-held-by-colleague").Should().ContainSingle().Which.TextContent.Trim().Should().Be(held);
            page.FindAll(".th-give-up").Should().BeEmpty();
            page.FindAll("input[type=checkbox]").Should().ContainSingle("the class the colleague teaches cannot be selected");
            page.Find(".th-replacement-all").Click();
            page.Find(".th-replacement-report").Click();

            _trainer.Verify(client => client.ProposeTrainerReplacementAsync(It.Is<ReplacementProposalHttpRequest>(
                proposal => proposal.OccurrenceIds.Single() == free.OccurrenceId)), administration ? Times.Never() : Times.Once());
            _admin.Verify(client => client.ProposeTrainerReplacementForAdministrationAsync(It.Is<ReplacementProposalHttpRequest>(
                proposal => proposal.OccurrenceIds.Single() == free.OccurrenceId)), administration ? Times.Once() : Times.Never());
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// A colleague agreed after the page was read. The refusal stays beside the session once its classes are read
    /// again, the class is no longer offered, and the next request clears the refusal.
    /// </summary>
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    public void AClassAColleagueAgreedToMeanwhile_IsRefusedInPlace(bool administration, bool report, bool readAgain)
    {
        var after = Held(colleague: false);
        var (trainerReads, adminReads) = (0, 0);
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(() => Read(ref trainerReads));
        _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(() => Read(ref adminReads));
        _trainer.SetupSequence(client => client.ProposeTrainerReplacementAsync(It.IsAny<ReplacementProposalHttpRequest>()))
            .ThrowsAsync(ApiExceptions.HeldByAColleague()).Returns(Task.CompletedTask);
        _admin.SetupSequence(client => client.ProposeTrainerReplacementForAdministrationAsync(It.IsAny<ReplacementProposalHttpRequest>()))
            .ThrowsAsync(ApiExceptions.HeldByAColleague()).Returns(Task.CompletedTask);
        IRenderedComponent<IComponent> page = administration ? Render<ReplacementAdministration>() : Render<TrainerReplacements>();
        page.Find(".th-replacement-all").Click();
        if (report)
        {
            page.Find(".th-replacement-report").Click();
        }
        else
        {
            page.Find("input[type=text]").Input(Guid.CreateVersion7().ToString());
            page.Find(".th-qualification input").Change(true);
            page.Find(".th-replacement-invite").Click();
        }

        page.WaitForAssertion(() => page.Find(".th-replacement-refusal").TextContent.Trim().Should().Be(ApiExceptions.ClassHeldByAColleague));
        page.FindAll(".th-held-by-colleague").Should().HaveCount(readAgain ? 1 : 0);
        Shown().Select(snack => snack.Message).Should().HaveCount(readAgain ? 0 : 1);
        if (!readAgain)
        {
            return;
        }

        page.Find(".th-replacement-all").Click();
        page.Find(".th-replacement-refusal").TextContent.Trim().Should().Be(ApiExceptions.ClassHeldByAColleague, "it says what to change");
        page.Find(".th-replacement-report").Click();
        page.WaitForAssertion(() => page.FindAll(".th-replacement-refusal").Should().BeEmpty());

        PagedHttpResponseOfReplacementSessionHttpResponse Read(ref int reads) => ++reads == 1 ? Duties(true)
            : readAgain ? after
            : throw ApiExceptions.Unreachable();
    }

    /// <summary>Any other refused proposal keeps its general sentence: the detail could describe the colleague's calendar.</summary>
    [Fact]
    public void ARefusedProposal_TellsNothingOfTheColleaguesCalendar()
    {
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(Duties(true));
        _trainer.Setup(client => client.ProposeTrainerReplacementAsync(It.IsAny<ReplacementProposalHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, "The trainer is unavailable at this time."));
        var page = Render<TrainerReplacements>();

        page.Find(".th-replacement-all").Click();
        page.Find(".th-replacement-report").Click();

        Shown().Select(snack => snack.Message).Should().Equal("Check the colleague, availability and times. Refresh if an invitation has expired.");
        page.FindAll(".th-replacement-refusal").Should().BeEmpty();
    }

    /// <summary>Canceling the confirmation leaves the appointment intact and makes no request.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PostponeNow_RequiresConfirmationAndNoCandidate(bool confirm)
    {
        var pageData = Duties(true);
        var appointment = pageData.Items.Single().Slots.First();
        _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(pageData);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ReplacementAdministration>();

        await page.InvokeAsync(() => page.Find(".th-postpone").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Postpone this class?"));
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == (confirm ? "Postpone now" : "Cancel")).Click();

        page.WaitForAssertion(() => _admin.Verify(client => client.PostponeOccurrenceForAdministrationAsync(
            It.Is<PostponeOccurrenceHttpRequest>(request => request.OccurrenceId == appointment.OccurrenceId
                && request.TrainingSessionId == _sessionId && request.ExpectedStart == appointment.StartsAt)),
            confirm ? Times.Once() : Times.Never()));
        _admin.Verify(client => client.ProposeTrainerReplacementForAdministrationAsync(It.IsAny<ReplacementProposalHttpRequest>()),
            Times.Never());
        _trainer.VerifyNoOtherCalls();
    }

    /// <summary>
    /// A class awaiting a new date says since when, to its trainer and to administration alike and
    /// in every language, so an old postponement reads as one. A class only awaiting cover says so
    /// instead (ENR-56, #310).
    /// </summary>
    /// <param name="administration">Whether administration reads the schedule.</param>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="since">How a class awaiting its date is worded.</param>
    /// <param name="uncovered">How a class awaiting cover is worded.</param>
    [Theory]
    [InlineData(false, "en", "Postponed on {0}, new date pending", "Replacement needed")]
    [InlineData(false, "fr", "Reporté le {0}, nouvelle date à convenir", "Remplaçant recherché")]
    [InlineData(false, "ru", "Перенос объявлен: {0}. Новая дата уточняется.", "Требуется замена")]
    [InlineData(true, "en", "Postponed on {0}, new date pending", "Replacement needed")]
    public void AClassAwaitingADate_SaysSinceWhen(bool administration, string culture, string since, string uncovered)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var postponedAt = new DateTimeOffset(2030, 3, 20, 9, 30, 0, TimeSpan.Zero);
            var duties = Duties(administration);
            var slots = duties.Items.Single().Slots;
            slots.First().NeedsReplacement = true;
            slots.First().Postponed = true;
            slots.First().PostponedAt = postponedAt;
            slots.Last().NeedsReplacement = true;
            _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(duties);
            _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(duties);

            var holds = administration
                ? Render<ReplacementAdministration>().FindAll(".th-replacement-hold")
                : Render<TrainerReplacements>().FindAll(".th-replacement-hold");

            holds.Select(hold => hold.TextContent.Trim()).Should().Equal(
                string.Format(CultureInfo.InvariantCulture, since, SessionTimes.Day(postponedAt)), uncovered);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>A postponement read without its instant still says that a new date is pending.</summary>
    [Fact]
    public void APostponementReadWithoutItsInstant_StillSaysANewDateIsPending()
    {
        var duties = Duties(true);
        duties.Items.Single().Slots.First().Postponed = true;
        _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(duties);

        var page = Render<ReplacementAdministration>();

        page.FindAll(".th-replacement-hold").Should().ContainSingle()
            .Which.TextContent.Trim().Should().Be("Postponed, new date pending");
    }

    /// <summary>A candidate change invalidates the earlier confirmation of competence.</summary>
    [Fact]
    public void Qualification_MustBeConfirmedForTheSelectedColleague()
    {
        _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(Duties(true));
        var page = Render<ReplacementAdministration>();
        page.Find(".th-replacement-all").Click();
        page.Find("input[type=text]").Input(Guid.CreateVersion7().ToString());
        page.Find(".th-replacement-invite").HasAttribute("disabled").Should().BeTrue();
        page.Find(".th-qualification input").Change(true);
        page.Find(".th-replacement-invite").HasAttribute("disabled").Should().BeFalse();
        var candidate = Guid.CreateVersion7();
        page.Find("input[type=text]").Input(candidate.ToString());
        page.Find(".th-replacement-invite").HasAttribute("disabled").Should().BeTrue();
        page.Find(".th-qualification input").Change(true);
        page.Find(".th-replacement-invite").Click();

        _admin.Verify(client => client.ProposeTrainerReplacementForAdministrationAsync(It.Is<ReplacementProposalHttpRequest>(
            proposal => proposal.CandidateId == candidate && proposal.QualificationConfirmed && proposal.OccurrenceIds.Count == 2)),
            Times.Once());
    }

    /// <summary>A confirmed replacement can see reports before attendance opens.</summary>
    [Fact]
    public void OnlyTheAssignedClass_OffersAbsenceReports()
    {
        var duties = Duties(false);
        var assigned = duties.Items.Single().Slots.First();
        assigned.InvitationId = null;
        assigned.CanViewAbsences = true;
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(duties);
        var attendance = new Mock<IAttendanceClient>();
        attendance.Setup(client => client.GetAbsenceReportsAsync(_sessionId, assigned.OccurrenceId, 1, 10))
            .ReturnsAsync(new PagedHttpResponseOfAbsenceReportHttpResponse { Items = [], Page = 1, TotalPages = 1 });
        Services.AddSingleton(attendance.Object);

        var page = Render<TrainerReplacements>();
        page.FindAll(".th-absences-toggle").Should().ContainSingle();
        page.Find(".th-absences-toggle").Click();

        page.WaitForAssertion(() => page.FindAll(".th-absences-empty").Should().ContainSingle());
        attendance.Verify(client => client.GetAbsenceReportsAsync(_sessionId, assigned.OccurrenceId, 1, 10), Times.Once);
    }

    /// <summary>
    /// CAN-07. One class is called off after its organizer reads what follows and gives a cause. The
    /// refusal of the last class says what to do instead, and the classes called off stay listed.
    /// </summary>
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, true, true)]
    public async Task CancelingAClass_AsksForACauseFirst(bool administration, bool confirm, bool refused)
    {
        var duties = Duties(administration);
        var session = duties.Items.Single();
        var slot = session.Slots.First();
        slot.CanCancel = true;
        session.CanceledOccurrences =
        [
            new CanceledOccurrenceHttpResponse
            {
                Id = Guid.CreateVersion7(), StartsAt = slot.StartsAt.AddDays(7), EndsAt = slot.EndsAt.AddDays(7),
                Cause = "Other", CanceledAt = slot.StartsAt.AddDays(-3), Note = "Strike"
            }
        ];
        _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(duties);
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(duties);
        if (refused)
        {
            _trainer.Setup(client => client.CancelOccurrenceAsync(It.IsAny<CancelOccurrenceHttpRequest>()))
                .ThrowsAsync(new ApiException<ProblemDetails>("refused", 400, null, new Dictionary<string, IEnumerable<string>>(),
                    new ProblemDetails { Detail = "Cancel the whole session instead." }, null));
        }

        var dialogs = Render<MudDialogProvider>();
        var snackbars = Render<MudSnackbarProvider>();
        IRenderedComponent<IComponent> page = administration
            ? Render<ReplacementAdministration>()
            : Render<TrainerReplacements>();
        page.Find(".th-canceled-occurrence").TextContent.Should().Contain("Note: Strike").And.Contain("Another reason");

        await page.InvokeAsync(() => page.Find(".th-cancel-occurrence").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("will not be replaced").And.Contain("Keep the class"));
        if (confirm)
        {
            var select = dialogs.FindComponent<MudSelect<string>>();
            await dialogs.InvokeAsync(() => select.Instance.SelectOption("VenueUnavailable"));
        }

        await dialogs.InvokeAsync(() => dialogs.Find(confirm ? ".th-cancel-confirm" : ".th-cancel-keep").Click());

        page.WaitForAssertion(() =>
        {
            _admin.Verify(client => client.CancelOccurrenceForAdministrationAsync(It.Is<CancelOccurrenceHttpRequest>(request =>
                    request.TrainingSessionId == _sessionId && request.OccurrenceId == slot.OccurrenceId
                    && request.ExpectedStart == slot.StartsAt && request.Cause == "VenueUnavailable" && request.Note == null)),
                Times.Exactly(administration && confirm ? 1 : 0));
            _trainer.Verify(client => client.CancelOccurrenceAsync(It.IsAny<CancelOccurrenceHttpRequest>()),
                Times.Exactly(!administration && confirm ? 1 : 0));
        });
        if (confirm)
        {
            snackbars.WaitForAssertion(() => snackbars.Markup.Should().Contain(
                refused ? "Cancel the whole session instead." : "Class canceled."));
        }
    }

    /// <summary>
    /// SES-29. Whoever moves a class reads its present place and the seats its room must keep, and
    /// sends the class as it was shown. A room the session refuses is told in the dialog, which stays
    /// open; a class changed meanwhile closes it and is read again.
    /// </summary>
    /// <param name="administration">Whether the administration asks.</param>
    /// <param name="refusal">The status the API refuses with, or none; 0 when it is out of reach.</param>
    /// <param name="message">What the organizer reads.</param>
    [Theory]
    [InlineData(true, null, "Place changed for this class.")]
    [InlineData(false, null, "Place changed for this class.")]
    [InlineData(false, 409, "Your calendar changed.")]
    [InlineData(false, 400, "The room is too small.")]
    [InlineData(false, 503, "The place could not be changed.")]
    public async Task MovingAClass_SendsItsNewPlace_AndTellsARefusal(bool administration, int? refusal, string message)
    {
        var duties = Duties(administration);
        var slot = duties.Items.Single().Slots.First();
        slot.CanChangeVenue = true;
        slot.OnsiteSeatsTaken = 7;
        slot.Venue = new OccurrenceVenueHttpResponse
        {
            Place = new TrainingSessionPlaceHttpResponse { Street = "Rue de la Loi 155", PostalCode = "1040", City = "Brussels" },
            OnsiteCapacity = 12
        };
        _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(duties);
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(duties);
        if (refusal is { } status)
        {
            _trainer.Setup(client => client.ChangeOccurrenceVenueAsync(It.IsAny<ChangeOccurrenceVenueHttpRequest>()))
                .ThrowsAsync(status == 503 ? ApiExceptions.Unreachable() : ApiExceptions.Refused(status, "The room is too small."));
        }

        var dialogs = Render<MudDialogProvider>();
        var snackbars = Render<MudSnackbarProvider>();
        IRenderedComponent<IComponent> page = administration
            ? Render<ReplacementAdministration>()
            : Render<TrainerReplacements>();

        await page.InvokeAsync(() => page.Find(".th-change-venue").Click());
        dialogs.WaitForAssertion(() => dialogs.Find(".th-venue-current").TextContent.Should().Contain("Rue de la Loi 155, 1040 Brussels").And.Contain("12"));
        dialogs.Find(".th-venue-taken").TextContent.Should().Contain("7");
        dialogs.Find(".th-venue-confirm").HasAttribute("disabled").Should().BeTrue("nothing names the new place yet");
        dialogs.Find(".th-venue-name input").Change("The Annex");
        dialogs.Find(".th-venue-room-code input").Change(" ");
        dialogs.Find(".th-venue-street input").Input("Rue Haute 5 ");
        dialogs.Find(".th-venue-postal-code input").Input("1000");
        dialogs.Find(".th-venue-city input").Input("Brussels");
        dialogs.Find(".th-venue-capacity input").Change("20");
        dialogs.Find(".th-venue-reason textarea").Input("Burst pipe.");

        await dialogs.InvokeAsync(() => dialogs.Find(".th-venue-confirm").Click());

        if (administration)
        {
            _admin.Verify(client => client.ChangeOccurrenceVenueForAdministrationAsync(
                It.Is<ChangeOccurrenceVenueHttpRequest>(request => Asks(request, slot))), Times.Once());
            _trainer.VerifyNoOtherCalls();
        }
        else
        {
            _trainer.Verify(client => client.ChangeOccurrenceVenueAsync(
                It.Is<ChangeOccurrenceVenueHttpRequest>(request => Asks(request, slot))), Times.Once());
        }

        if (refusal is 400 or 503)
        {
            dialogs.WaitForAssertion(() => dialogs.Find(".th-venue-error").TextContent.Should().Contain(message));
        }
        else
        {
            snackbars.WaitForAssertion(() => snackbars.Markup.Should().Contain(message));
            dialogs.WaitForAssertion(() => dialogs.FindAll(".th-venue-confirm").Should().BeEmpty());
        }
    }

    /// <summary>Backing out of the dialog leaves the class where it is.</summary>
    [Fact]
    public async Task BackingOutOfAMove_SendsNothing()
    {
        var duties = Duties(false);
        duties.Items.Single().Slots.First().CanChangeVenue = true;
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(duties);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<TrainerReplacements>();

        await page.InvokeAsync(() => page.Find(".th-change-venue").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-venue-cancel").Should().ContainSingle());
        dialogs.FindAll(".th-venue-current").Should().BeEmpty("this class names no place yet");
        await dialogs.InvokeAsync(() => dialogs.Find(".th-venue-cancel").Click());

        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-venue-cancel").Should().BeEmpty());
        _trainer.Verify(client => client.ChangeOccurrenceVenueAsync(It.IsAny<ChangeOccurrenceVenueHttpRequest>()), Times.Never());
        _trainer.Verify(client => client.GetReplacementSessionsAsync(1, 10), Times.Once());
    }

    private static async Task GiveUpFirstClassAsync(IRenderedComponent<TrainerReplacements> page, IRenderedComponent<MudDialogProvider> dialogs)
    {
        await page.InvokeAsync(() => page.Find(".th-give-up").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog-actions button").Should().HaveCount(2));
        await dialogs.InvokeAsync(() => dialogs.FindAll(".mud-dialog-actions button")
            .Single(button => button.TextContent.Trim() == "I can no longer teach this class").Click());
    }

    // The colleague reads the two classes they agreed to teach. Whoever organizes the session reads that the first is
    // taught by a colleague, beside one that still awaits nobody.
    private PagedHttpResponseOfReplacementSessionHttpResponse Held(bool colleague)
    {
        var duties = Duties(true);
        foreach (var slot in duties.Items.Single().Slots)
        {
            slot.CanGiveUp = colleague;
            slot.CanPropose = slot.CanPostpone = !colleague;
        }

        var held = duties.Items.Single().Slots.First();
        held.HeldByAColleague = !colleague;
        held.CanPropose = false;
        return duties;
    }

    private PagedHttpResponseOfReplacementSessionHttpResponse Only(ReplacementSlotHttpResponse slot)
    {
        var duties = Duties(true);
        duties.Items.Single().Slots = [slot];
        return duties;
    }

    private bool Names(OwnClassHttpRequest request, ReplacementSlotHttpResponse slot) =>
        request.TrainingSessionId == _sessionId && request.OccurrenceId == slot.OccurrenceId && request.ExpectedStart == slot.StartsAt;

    private bool Asks(ChangeOccurrenceVenueHttpRequest request, ReplacementSlotHttpResponse slot) =>
        request.TrainingSessionId == _sessionId && request.OccurrenceId == slot.OccurrenceId
        && request.ExpectedStart == slot.StartsAt && request.OnsiteCapacity == 20 && request.Reason == "Burst pipe."
        && request.Place is { VenueName: "The Annex", RoomCode: null, Street: "Rue Haute 5", PostalCode: "1000", City: "Brussels", AccessInstructions: null };

    private PagedHttpResponseOfReplacementSessionHttpResponse Duties(bool administration)
    {
        var start = new DateTimeOffset(2030, 3, 25, 8, 0, 0, TimeSpan.Zero);
        return new PagedHttpResponseOfReplacementSessionHttpResponse
        {
            Page = 1,
            TotalPages = 1,
            Items =
            [
                new ReplacementSessionHttpResponse
                {
                    TrainingSessionId = _sessionId,
                    Title = "Test",
                    Slots = [Slot(start), Slot(start.AddDays(1))]
                }
            ]
        };

        ReplacementSlotHttpResponse Slot(DateTimeOffset begins) => new()
        {
            OccurrenceId = Guid.CreateVersion7(),
            StartsAt = begins,
            EndsAt = begins.AddHours(2),
            CanPropose = administration,
            CanPostpone = administration,
            InvitationId = administration ? null : _invitationId,
            ExpiresAt = administration ? null : start
        };
    }
}
