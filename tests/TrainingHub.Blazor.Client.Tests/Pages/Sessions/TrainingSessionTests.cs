using System.Globalization;
using AwesomeAssertions;
using AwesomeAssertions.Execution;
using Bunit;
using Bunit.TestDoubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Authorization;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.Blazor.Client.Infrastructure;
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
    private const string ScheduleChanges = ".th-planning-add, .th-planning-repeat, .th-planning-move, .th-planning-remove";
    private const string NoticeOfWhatIsFrozen = ".th-session-frozen, .th-session-guest, .th-session-place-changed";

    private static readonly Guid TrainingId = Guid.CreateVersion7();

    private readonly BunitAuthorizationContext _caller;
    private readonly Mock<ITrainingSessionClient> _sessions = new();
    private readonly Mock<ITrainingClient> _trainings = new();

    /// <summary>Registers the clients, the training answering its title.</summary>
    public TrainingSessionTests()
    {
        _caller = this.AddAuthorization();
        Services.AddSingleton(_sessions.Object);
        Services.AddSingleton(Mock.Of<IAttendanceClient>());
        Services.AddSingleton(_trainings.Object);
        _trainings
            .Setup(client => client.GetTrainingByIdAsync(TrainingId))
            .ReturnsAsync(TrainingSessionSamples.Training(TrainingId, "Domain-Driven Design"));
    }

    /// <summary>Without a shared reference the trainer can invite only the next waiting member.</summary>
    [Fact]
    public void AfterClose_OffersWaitingPriorityBeforeDirectInvitations()
    {
        var session = Reading(TrainingSessionSamples.Published(TrainingId, seatsTaken: 4));
        session.EnrollmentClosesAt = DateTimeOffset.UtcNow.AddDays(-1);
        foreach (var day in session.Occurrences)
        {
            day.StartsAt = DateTimeOffset.UtcNow.AddDays(1);
            day.EndsAt = day.StartsAt.AddHours(2);
        }

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, session.Id));

        page.WaitForAssertion(() => page.Find(".th-invite-onsite").HasAttribute("disabled").Should().BeTrue());
        page.Find(".th-invite-next").Click();
        _sessions.Verify(client => client.InviteAfterCloseAsync(session.Id,
            It.Is<LateInvitationHttpRequest>(request => request.MemberId == null && !request.Remote)), Times.Once);
    }

    /// <summary>A full room still permits remote invitations, subject to the server's deadline.</summary>
    [Fact]
    public void AfterClose_FullRoomAllowsOnlyRemoteAndShowsAStaleRefusal()
    {
        var session = Reading(TrainingSessionSamples.Published(TrainingId, seatsTaken: 12));
        var member = Guid.CreateVersion7();
        session.EnrollmentClosesAt = DateTimeOffset.UtcNow.AddDays(-1);
        foreach (var day in session.Occurrences)
        {
            day.StartsAt = DateTimeOffset.UtcNow.AddDays(1);
            day.EndsAt = day.StartsAt.AddHours(2);
        }

        _sessions.Setup(client => client.InviteAfterCloseAsync(session.Id,
                It.Is<LateInvitationHttpRequest>(request => request.MemberId == member && request.Remote)))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, "The session has begun."));
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, session.Id));

        page.WaitForAssertion(() => page.Find(".th-invite-remote").HasAttribute("disabled").Should().BeTrue());
        page.FindAll(".th-invite-next").Should().BeEmpty();
        page.FindAll(".th-invite-onsite").Should().BeEmpty();
        page.Find(".th-late-invitation input").Input(member.ToString());
        page.Find(".th-invite-remote").Click();
        page.WaitForAssertion(() => Shown().Should().Contain(item => item.Message == "The session has begun."));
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

    /// <summary>Even with no seats taken, enrollment history rules out both destructive transitions.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EnrollmentHistory_PreventsReturningToDraftAndDiscarding(bool legacyDraft)
    {
        var session = legacyDraft ? TrainingSessionSamples.Draft(TrainingId) : TrainingSessionSamples.Published(TrainingId);
        session.EnrollmentHasBegun = true;
        Reading(session);

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, session.Id));

        page.WaitForAssertion(() => page.FindAll(".th-session-frozen").Should().ContainSingle());
        page.FindAll(".th-session-unpublish").Should().BeEmpty();
        page.FindAll(".th-session-discard").Should().BeEmpty();
    }

    /// <summary>A room taken while the draft was open leaves it available for correction.</summary>
    [Fact]
    public void PublishingWithABookedRoom_ShowsTheRefusalAndKeepsTheDraft()
    {
        var draft = Reading(TrainingSessionSamples.Draft(TrainingId));
        _sessions.Setup(client => client.PublishTrainingSessionAsync(draft.Id))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, ApiExceptions.RoomUnavailable));
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, draft.Id));

        page.Find(".th-session-publish").Click();

        page.WaitForAssertion(() => page.Find(".th-session-publish-needs").TextContent.Should().Contain(ApiExceptions.RoomUnavailable));
        page.FindAll(".th-session-publish").Should().ContainSingle();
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
    /// SES-19, SES-20. The first enrollment leaves the seats of the room and the remote room open,
    /// even once everyone has withdrawn, and the page says so.
    /// </summary>
    [Theory]
    [InlineData("Published", false)]
    [InlineData("Published", true)]
    [InlineData("Draft", false)]
    public async Task OnceSomebodyEnrolled_TheRoomStillChanges(string status, bool kept)
    {
        var session = TrainingSessionSamples.Published(TrainingId);
        session.Status = status;
        session.EnrollmentHasBegun = true;
        session.KeptForItsParticipants = kept;

        var page = await DescriptionOfAsync(session);

        page.FindAll(".th-session-frozen").Should().ContainSingle();
        page.Find(".th-delivery-street input").HasAttribute("disabled").Should().BeTrue();
        page.Find(".th-delivery-onsite-capacity input").HasAttribute("disabled").Should().BeFalse();
        page.Find(".th-delivery-remote-url input").HasAttribute("disabled").Should().BeFalse();
        page.FindAll(".th-period-save, .th-minimum-save, .th-price-save").Should().BeEmpty();

        page.Find(".th-delivery-save").Click();

        page.WaitForAssertion(() => _sessions.Verify(client => client.ChangeTrainingSessionDeliveryAsync(
            session.Id, "\"v1\"", It.IsAny<ChangeTrainingSessionDeliveryHttpRequest>()), Times.Once()));
        page.WaitForAssertion(() => _sessions.Verify(client => client.GetTrainingSessionByIdAsync(session.Id), Times.Exactly(2)));
    }

    /// <summary>A final session and a suspended trainer change no room, and no notice says otherwise.</summary>
    [Theory]
    [InlineData("Completed", false)]
    [InlineData("Canceled", false)]
    [InlineData("Published", true)]
    public async Task WhenNothingMayChange_TheRoomIsReadOnly(string status, bool suspended)
    {
        var session = TrainingSessionSamples.Published(TrainingId, seatsTaken: 1);
        session.Status = status;
        Standing.Setup(source => source.GetAsync()).ReturnsAsync(new TrainerStanding(suspended, null));

        var page = await DescriptionOfAsync(session);

        page.Find(".th-delivery-onsite-capacity input").HasAttribute("disabled").Should().BeTrue();
        page.Find(".th-delivery-remote-url input").HasAttribute("disabled").Should().BeTrue();
        page.FindAll(".th-delivery-save, .th-session-frozen").Should().BeEmpty();
    }

    /// <summary>The notice names what still changes in every language.</summary>
    [Theory]
    [InlineData("en", "change the number of seats on site and update the remote room")]
    [InlineData("fr", "modifier le nombre de places en présentiel et mettre à jour la salle à distance")]
    [InlineData("ru", "менять число очных мест и обновлять онлайн-комнату")]
    public void TheFrozenNotice_NamesWhatStillChanges(string culture, string words)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var session = Reading(TrainingSessionSamples.Published(TrainingId, seatsTaken: 1));

            var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, session.Id));

            page.WaitForAssertion(() => page.Find(".th-session-frozen").TextContent.Should().Contain(words));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>LIF-14. A completed session nobody ever joined changes no more than one somebody attended.</summary>
    [Fact]
    public async Task ACompletedSessionNobodyJoined_OffersNoChange()
    {
        var session = TrainingSessionSamples.Published(TrainingId);
        session.Status = "Completed";

        var page = await DescriptionOfAsync(session);

        page.FindAll(".th-description-delivery input:not([disabled]), .th-description-delivery textarea:not([disabled]), .th-description-period input:not([disabled]), .th-description-minimum input:not([disabled]), .th-description-price input:not([disabled])").Should().BeEmpty();
        page.FindAll(".th-delivery-save, .th-period-save, .th-minimum-save, .th-price-save").Should().BeEmpty();
        page.FindAll(NoticeOfWhatIsFrozen).Should().BeEmpty();

        await page.InvokeAsync(() => page.FindComponent<MudTabs>().Instance.ActivatePanelAsync(0, false));
        page.WaitForAssertion(() => page.FindAll(".th-planning-day").Should().HaveCount(2));
        page.FindAll(ScheduleChanges).Should().BeEmpty();
    }

    /// <summary>
    /// ENR-83. A guest from another session freezes the schedule of a session nobody enrolled in: its
    /// occurrences are rescheduled, and it does not go back to draft.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGuest_LeavesOnlyTheRescheduleToTheSchedule(bool remote)
    {
        var session = Reading(TrainingSessionSamples.WithAGuest(TrainingId, remote));

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, session.Id));

        page.WaitForAssertion(() => page.FindAll(".th-planning-day").Should().HaveCount(2));
        using (new AssertionScope())
        {
            page.FindAll(ScheduleChanges).Should().BeEmpty();
            page.FindAll(".th-session-unpublish").Should().BeEmpty();
            page.FindAll(".th-session-cancel").Should().ContainSingle();
            page.FindAll(".th-planning-reschedule").Should().HaveCount(2);
            page.FindAll(".th-session-guest").Should().ContainSingle();
        }

        page.FindAll(".th-session-frozen, .th-session-place-changed").Should().BeEmpty();
    }

    /// <summary>
    /// SES-17. A guest, or an occurrence moved elsewhere and even moved back, freezes the mode and the
    /// place alone: the room, the enrollment period, the minimum and the price still change.
    /// </summary>
    [Theory]
    [InlineData("guest", ".th-session-guest")]
    [InlineData("moved", ".th-session-place-changed")]
    [InlineData("moved back", ".th-session-place-changed")]
    public async Task AFrozenPlace_LeavesTheRestOfTheDescriptionOpen(string situation, string notice)
    {
        var session = situation switch
        {
            "guest" => TrainingSessionSamples.WithAGuest(TrainingId),
            "moved" => TrainingSessionSamples.WithAMovedDay(TrainingId, "Rue Haute 5"),
            _ => TrainingSessionSamples.WithAMovedDay(TrainingId, "Rue Haute 5", "Rue de la Loi 16")
        };

        var page = await DescriptionOfAsync(session);

        page.Find(".th-delivery-mode input").HasAttribute("disabled").Should().BeTrue();
        page.Find(".th-delivery-street input").HasAttribute("disabled").Should().BeTrue();
        page.Find(".th-delivery-onsite-capacity input").HasAttribute("disabled").Should().BeFalse();
        page.Find(".th-delivery-remote-url input").HasAttribute("disabled").Should().BeFalse();
        page.FindAll(".th-delivery-save, .th-period-save, .th-minimum-save, .th-price-save").Should().HaveCount(4);
        page.FindAll(NoticeOfWhatIsFrozen).Should().ContainSingle();
        page.FindAll(notice).Should().ContainSingle();
    }

    /// <summary>
    /// While seats are held before the opening, the trainer reads how many, in every language. The
    /// enrollment period and the return to draft wait; the place, the price and the minimum still change.
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="notice">What the trainer reads.</param>
    [Theory]
    [InlineData("en", "Seats held for members who were already waiting: 2. Until they answer or enrollment opens, the enrollment period stays fixed and the session cannot return to draft.")]
    [InlineData("fr", "Places réservées à des membres qui attendaient déjà : 2. Tant qu’ils n’ont pas répondu et que les inscriptions ne sont pas ouvertes, la période d’inscription reste fixe et la session ne peut pas repasser en brouillon.")]
    [InlineData("ru", "Мест зарезервировано для тех, кто уже ждал: 2. Пока они не ответят или не откроется запись, период записи не меняется, а сессию нельзя вернуть в черновик.")]
    public async Task SeatsHeldBeforeTheOpening_AreCounted_AndFreezeTheOpeningAlone(string culture, string notice)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var session = TrainingSessionSamples.Published(TrainingId);
            session.PrioritySeatsHeld = 2;

            var page = await DescriptionOfAsync(session);

            page.Find(".th-session-priority").TextContent.Trim().Should().Be(notice);
            page.FindAll(".th-session-unpublish, .th-period-save").Should().BeEmpty();
            page.Find(".th-period-opens-on input").HasAttribute("disabled").Should().BeTrue();
            page.FindAll(".th-session-cancel, .th-delivery-save, .th-minimum-save, .th-price-save").Should().HaveCount(4);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>Without a seat held, nothing is said of one, and the period and the return to draft stay open.</summary>
    [Fact]
    public async Task WithoutASeatHeld_NothingIsSaidNorFrozen()
    {
        var page = await DescriptionOfAsync(TrainingSessionSamples.Published(TrainingId));

        page.FindAll(".th-session-priority").Should().BeEmpty();
        page.FindAll(".th-session-unpublish, .th-period-save").Should().HaveCount(2);
    }

    /// <summary>
    /// A seat offered while the page stayed open refuses the return to draft by name, and the page then
    /// shows the seat held.
    /// </summary>
    [Fact]
    public void ASeatHeldSinceThePageWasRead_RefusesTheReturnToDraft()
    {
        const string refusal = "A member of an earlier waiting list holds a seat until they answer or enrollment opens.";
        var session = Reading(TrainingSessionSamples.Published(TrainingId));
        _sessions.Setup(client => client.UnpublishTrainingSessionAsync(session.Id))
            .Callback(() => session.PrioritySeatsHeld = 1)
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, refusal));
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, session.Id));
        page.WaitForAssertion(() => page.FindAll(".th-session-unpublish").Should().ContainSingle());

        page.Find(".th-session-unpublish").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(refusal));
        page.WaitForAssertion(() => page.FindAll(".th-session-priority").Should().ContainSingle());
        page.FindAll(".th-session-unpublish").Should().BeEmpty();
    }

    /// <summary>
    /// A seat held since the page was read refuses a new enrollment period by name, and the page then
    /// closes the fields.
    /// </summary>
    [Fact]
    public async Task ASeatHeldSinceThePageWasRead_RefusesANewEnrollmentPeriod()
    {
        const string refusal = "A member of an earlier waiting list holds a seat until they answer or enrollment opens.";
        var session = TrainingSessionSamples.Published(TrainingId);
        _sessions.Setup(client => client.ChangeTrainingSessionEnrollmentPeriodAsync(
                session.Id, It.IsAny<string>(), It.IsAny<ChangeTrainingSessionEnrollmentPeriodHttpRequest>()))
            .Callback(() => session.PrioritySeatsHeld = 1)
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, refusal));
        var page = await DescriptionOfAsync(session);

        page.Find(".th-period-save").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(refusal));
        page.WaitForAssertion(() => page.FindAll(".th-period-save").Should().BeEmpty());
        page.Find(".th-period-opens-on input").HasAttribute("disabled").Should().BeTrue();
        page.FindAll(".th-session-priority").Should().ContainSingle();
    }

    /// <summary>SES-29. An occurrence moved elsewhere freezes no schedule: the session is still planned and taken back to draft.</summary>
    [Fact]
    public void AMovedDay_LeavesTheScheduleOpen()
    {
        var session = Reading(TrainingSessionSamples.WithAMovedDay(TrainingId, "Rue Haute 5"));

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, session.Id));

        page.WaitForAssertion(() => page.FindAll(".th-session-place-changed").Should().ContainSingle());
        page.FindAll(".th-planning-move").Should().HaveCount(2);
        page.FindAll(".th-planning-add").Should().ContainSingle();
        page.FindAll(".th-session-unpublish").Should().ContainSingle();
    }

    /// <summary>Each reason the place is frozen is told when both hold, and neither to a suspended trainer.</summary>
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void AGuestAndAMovedDay_AreBothTold_UnlessTheTrainerIsSuspended(bool suspended, int notices)
    {
        var session = TrainingSessionSamples.WithAMovedDay(TrainingId, "Rue Haute 5");
        session.Occurrences[1].OnsiteSeatsTaken = 1;
        Reading(session);
        Standing.Setup(source => source.GetAsync()).ReturnsAsync(new TrainerStanding(suspended, null));

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, session.Id));

        page.WaitForAssertion(() => page.FindAll(".th-planning-day").Should().HaveCount(2));
        page.FindAll(".th-session-guest").Should().HaveCount(notices);
        page.FindAll(".th-session-place-changed").Should().HaveCount(notices);
        page.FindAll(ScheduleChanges).Should().BeEmpty();
    }

    /// <summary>After the first enrollment one notice says it all: a guest or a moved occurrence freezes nothing more.</summary>
    [Fact]
    public void OnceSomebodyEnrolled_TheFirstEnrollmentIsTheOnlyReasonTold()
    {
        var session = TrainingSessionSamples.WithAMovedDay(TrainingId, "Rue Haute 5");
        session.EnrollmentHasBegun = true;
        session.Occurrences[1].OnsiteSeatsTaken = 1;
        Reading(session);

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, session.Id));

        page.WaitForAssertion(() => page.FindAll(".th-session-frozen").Should().ContainSingle());
        page.FindAll(".th-session-guest, .th-session-place-changed").Should().BeEmpty();
    }

    /// <summary>
    /// ENR-83. Once somebody enrolled, a seat taken by a guest of another session is explained beside the count that includes
    /// it, also to a suspended trainer. A class with as many seats as participants has nothing to explain, nor has one that
    /// began before somebody left: it keeps the seat they had.
    /// </summary>
    [Theory]
    [InlineData("en", 1, false, 1, "A guest from another session has a seat")]
    [InlineData("fr", 1, true, 1, "Un invité venu d’une autre session a une place")]
    [InlineData("ru", 0, false, 1, "За гостем из другой сессии закреплено место")]
    [InlineData("en", 2, false, 0, null)]
    [InlineData("en", 1, false, 0, null, -1)]
    public void ASeatTakenByAGuest_IsExplained_BesideTheParticipants(
        string culture, int participants, bool suspended, int notices, string? sentence, int startsIn = 5)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var session = TrainingSessionSamples.WithAGuest(TrainingId, remote: suspended);
            session.EnrollmentHasBegun = true;
            session.OnsiteSeatsTaken = participants;
            session.Occurrences[0].OnsiteSeatsTaken += Math.Min(participants, 1);
            session.Occurrences[0].StartsAt = DateTimeOffset.UtcNow.AddDays(startsIn);
            session.Occurrences[1].OnsiteSeatsTaken = participants;
            Standing.Setup(source => source.GetAsync()).ReturnsAsync(new TrainerStanding(suspended, null));
            Reading(session);

            var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, session.Id));

            page.WaitForAssertion(() => page.FindAll(".th-planning-day").Should().HaveCount(2));
            page.FindAll(".th-session-guest-seat").Should().HaveCount(notices)
                .And.OnlyContain(notice => notice.TextContent.Contains(sentence!));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>Each notice says in every language who or what freezes the place, and what a guest leaves open.</summary>
    [Theory]
    [InlineData("en", "A guest from another session", "You can reschedule an occurrence", "The place of at least one occurrence was changed separately")]
    [InlineData("fr", "Un invité venu d’une autre session", "Vous pouvez reprogrammer une séance", "Le lieu d’au moins une séance a été modifié séparément")]
    [InlineData("ru", "За гостем из другой сессии", "Занятие можно перенести", "Место проведения хотя бы одного занятия изменено отдельно")]
    public void TheNotices_SayWhatFreezesThePlace(string culture, string guest, string open, string moved)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var session = TrainingSessionSamples.WithAMovedDay(TrainingId, "Rue Haute 5");
            session.Occurrences[1].OnsiteSeatsTaken = 1;
            Reading(session);

            var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, session.Id));

            page.WaitForAssertion(() => page.Find(".th-session-guest").TextContent.Should().Contain(guest).And.Contain(open));
            page.Find(".th-session-place-changed").TextContent.Should().Contain(moved);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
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

    /// <summary>The planning tab edits the version the page read, so the server can refuse a stale one.</summary>
    [Fact]
    public async Task RemovingAnOccurrence_SendsTheVersionThePageRead()
    {
        var draft = Reading(TrainingSessionSamples.Draft(TrainingId));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, draft.Id));
        page.WaitForAssertion(() => page.FindAll(".th-planning-remove").Should().NotBeEmpty());

        await page.InvokeAsync(() => page.Find(".th-planning-remove").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog-actions button").Should().NotBeEmpty());
        dialogs.FindAll(".mud-dialog-actions button")[^1].Click();

        page.WaitForAssertion(() => _sessions.Verify(client => client.RemoveTrainingOccurrenceAsync(
            draft.Id, It.IsAny<Guid>(), "\"v1\""), Times.Once()));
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
    /// Publishing before enrollment opens says when it opens to everybody, even when the session
    /// cannot be read again.
    /// </summary>
    /// <param name="readAgain">Whether the session is read after the publication.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PublishingBeforeTheOpening_SaysWhenItOpens(bool readAgain)
    {
        var draft = TrainingSessionSamples.Draft(TrainingId);
        var opening = DateTimeOffset.UtcNow.AddDays(10);
        draft.EnrollmentOpensAt = opening;
        Reading(draft);
        if (!readAgain)
        {
            _sessions.Setup(client => client.PublishTrainingSessionAsync(draft.Id))
                .Callback(() => _sessions.Setup(client => client.GetTrainingSessionByIdAsync(draft.Id))
                    .ThrowsAsync(ApiExceptions.Unreachable()))
                .Returns(Task.CompletedTask);
        }

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, draft.Id));
        page.WaitForAssertion(() => page.FindAll(".th-session-publish").Should().ContainSingle());

        page.Find(".th-session-publish").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(
            $"Session published. Enrollment opens to everybody on {SessionTimes.Day(opening)} at {SessionTimes.Time(opening)}."));
    }

    /// <summary>An opening changed elsewhere since the page was read is the one the trainer is told after publishing.</summary>
    [Fact]
    public void PublishingAfterTheOpeningChanged_SaysTheOneReadAfterward()
    {
        var draft = TrainingSessionSamples.Draft(TrainingId);
        draft.EnrollmentOpensAt = DateTimeOffset.UtcNow.AddDays(10);
        Reading(draft);
        var opening = DateTimeOffset.UtcNow.AddDays(20);
        _sessions.Setup(client => client.PublishTrainingSessionAsync(draft.Id))
            .Callback(() =>
            {
                var published = TrainingSessionSamples.Draft(TrainingId);
                published.Id = draft.Id;
                published.EnrollmentOpensAt = opening;
                Reading(published);
            })
            .Returns(Task.CompletedTask);
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, draft.Id));
        page.WaitForAssertion(() => page.FindAll(".th-session-publish").Should().ContainSingle());

        page.Find(".th-session-publish").Click();

        page.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(
            $"Session published. Enrollment opens to everybody on {SessionTimes.Day(opening)} at {SessionTimes.Time(opening)}."));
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

    /// <summary>A session under way can be canceled, but cannot go back to draft.</summary>
    [Fact]
    public void ASessionUnderWay_OffersCancellationButNoReturnToDraft()
    {
        var published = TrainingSessionSamples.Published(TrainingId);
        var now = DateTimeOffset.UtcNow;
        var first = published.Occurrences.First();
        first.StartsAt = now.AddHours(-1);
        first.EndsAt = now.AddHours(1);
        Reading(published);

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, published.Id));

        page.WaitForAssertion(() => page.FindAll(".th-session-cancel").Should().ContainSingle());
        page.FindAll(".th-session-unpublish").Should().BeEmpty();
    }

    /// <summary>A published session nobody joined is taken back to a draft.</summary>
    [Fact]
    public void APublishedSessionNobodyJoined_IsTakenBackToADraft()
    {
        var published = TrainingSessionSamples.Published(TrainingId);
        var nextStart = DateTimeOffset.UtcNow.AddDays(1);
        foreach (var day in published.Occurrences)
        {
            day.StartsAt = nextStart;
            day.EndsAt = nextStart.AddHours(3);
            nextStart = nextStart.AddDays(1);
        }

        Reading(published);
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

    /// <summary>
    /// Canceling a published session asks for its cause, sends the cause and the note chosen, says
    /// so and reads the session again.
    /// </summary>
    [Fact]
    public void CancelingAPublishedSession_SendsTheCauseAndNoteChosen()
    {
        var published = Reading(TrainingSessionSamples.Published(TrainingId, seatsTaken: 2));
        var dialogs = DialogAnswering<CancelSessionDialog>(new SessionCancellationChoice("TrainerUnavailable", "Surgery."));
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, published.Id));
        page.WaitForAssertion(() => page.FindAll(".th-session-cancel").Should().ContainSingle());

        page.Find(".th-session-cancel").Click();

        page.WaitForAssertion(() => _sessions.Verify(client => client.CancelTrainingSessionAsync(
            published.Id,
            It.Is<CancelTrainingSessionHttpRequest>(request => request.Cause == "TrainerUnavailable" && request.Note == "Surgery."))));
        page.WaitForAssertion(() => Shown().Should().Contain(snackbar => snackbar.Message == "Session canceled."));
        _sessions.Verify(client => client.GetTrainingSessionByIdAsync(published.Id), Times.Exactly(2));
        dialogs.Verify(service => service.ShowAsync<CancelSessionDialog>("Cancel this session?", It.IsAny<DialogParameters>(), It.IsAny<DialogOptions>()));
    }

    /// <summary>Keeping the session in the dialog cancels nothing.</summary>
    [Fact]
    public void KeepingTheSession_CancelsNothing()
    {
        var published = Reading(TrainingSessionSamples.Published(TrainingId));
        DialogAnswering<CancelSessionDialog>(null);
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, published.Id));
        page.WaitForAssertion(() => page.FindAll(".th-session-cancel").Should().ContainSingle());

        page.Find(".th-session-cancel").Click();

        _sessions.Verify(client => client.CancelTrainingSessionAsync(It.IsAny<Guid>(), It.IsAny<CancelTrainingSessionHttpRequest>()), Times.Never);
        _sessions.Verify(client => client.GetTrainingSessionByIdAsync(published.Id), Times.Once);
    }

    /// <summary>
    /// A published session somebody joined offers to reschedule its days, and lists who enrolled
    /// in a tab of its own.
    /// </summary>
    [Fact]
    public void ASessionSomebodyJoined_OffersToRescheduleAndListsItsParticipants()
    {
        var published = Reading(TrainingSessionSamples.Published(TrainingId, seatsTaken: 2));
        _sessions
            .Setup(client => client.GetTrainingSessionParticipantsAsync(published.Id, It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(new PagedHttpResponseOfSessionParticipantHttpResponse { Items = [], Page = 1, PageSize = 20 });

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, published.Id));

        page.WaitForAssertion(() => page.FindAll(".th-planning-reschedule").Should().HaveCount(2));
        page.Markup.Should().Contain("Participants");
        page.Markup.Should().Contain("Evaluations");
    }

    /// <summary>The refusal needs both policies, even if an administrator also holds a trainer claim.</summary>
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task OnlyATrainerWhoIsAMemberCanRefuseAnEnrollment(bool administrator, int actions)
    {
        _caller.SetAuthorized("trainer");
        if (administrator)
        {
            _caller.SetRoles(SessionRoles.Administrator);
            _caller.SetPolicies(SessionPolicies.Trainer);
        }
        else
        {
            _caller.SetPolicies(SessionPolicies.Trainer, SessionPolicies.Member);
        }

        var published = Reading(TrainingSessionSamples.Published(TrainingId, seatsTaken: 1));
        published.ReconfirmedCount = 10;
        published.PendingCount = 2;
        var participant = new SessionParticipantHttpResponse
        {
            EnrollmentId = Guid.CreateVersion7(),
            Firstname = "Ada",
            Seat = "Onsite",
            CanRefuse = true,
            EnrolledAt = TrainingSessionSamples.StartsAt.AddDays(-10)
        };
        _sessions.Setup(client => client.GetTrainingSessionParticipantsAsync(published.Id, 1, 20))
            .ReturnsAsync(new PagedHttpResponseOfSessionParticipantHttpResponse
            {
                Items = [participant],
                Page = 1,
                TotalCount = 1,
                TotalPages = 1
            });
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, published.Id));

        await page.InvokeAsync(() => page.FindComponent<MudTabs>().Instance.ActivatePanelAsync(2, false));

        page.WaitForAssertion(() => page.Find(".th-participant-name").TextContent.Should().Contain("Ada"));
        page.Find(".th-reconfirmation-counts").TextContent.Should().Contain("Attendance reconfirmed by 10. Awaiting a reply from 2.");
        page.FindAll(".th-participant-refuse").Should().HaveCount(actions);
    }

    /// <summary>The survey of a session has its own tab once the session is completed, and none before (ADR 0204).</summary>
    [Theory]
    [InlineData("Completed", true)]
    [InlineData("Published", false)]
    public async Task TheSurvey_HasATabOnceTheSessionIsCompleted(string status, bool offered)
    {
        var session = TrainingSessionSamples.Published(TrainingId);
        session.Status = status;
        Reading(session);
        var feedback = new Mock<IFeedbackClient>();
        feedback.Setup(client => client.GetSessionFeedbackAsync(session.Id))
            .ReturnsAsync(new SessionFeedbackHttpResponse { Availability = "TooFewAnswers" });
        Services.AddSingleton(feedback.Object);
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, session.Id));
        var tabs = page.FindComponent<MudTabs>().Instance;
        tabs.Panels.Should().HaveCount(offered ? 5 : 4);

        if (offered)
        {
            await page.InvokeAsync(() => tabs.ActivatePanelAsync(4, false));
            page.WaitForAssertion(() => page.FindAll(".th-feedback-too-few").Should().ContainSingle());
        }
    }

    /// <summary>A draft was offered to nobody, so it has no participants to list.</summary>
    [Fact]
    public void ADraft_HasNoParticipantsTab()
    {
        var draft = Reading(TrainingSessionSamples.Draft(TrainingId));

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, draft.Id));

        page.WaitForAssertion(() => page.FindAll(".th-session-publish").Should().ContainSingle());
        page.Markup.Should().NotContain("Participants");
        page.Markup.Should().NotContain("Evaluations");
        page.FindAll(".th-session-cancel, .th-planning-reschedule").Should().BeEmpty();
    }

    /// <summary>A session whose every day is over was delivered, so it offers no cancellation.</summary>
    [Fact]
    public void ASessionThatIsOver_OffersNoCancellation()
    {
        var over = TrainingSessionSamples.Published(TrainingId, seatsTaken: 2);
        foreach (var occurrence in over.Occurrences)
        {
            occurrence.StartsAt = DateTimeOffset.UtcNow.AddDays(-3);
            occurrence.EndsAt = DateTimeOffset.UtcNow.AddDays(-3).AddHours(3);
        }

        Reading(over);

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, over.Id));

        page.WaitForAssertion(() => page.FindAll(".th-session-status").Should().ContainSingle());
        page.FindAll(".th-session-cancel").Should().BeEmpty();
    }

    /// <summary>A session the trainer canceled says when, why, and what they wrote.</summary>
    [Fact]
    public void ASessionTheTrainerCanceled_SaysWhenWhyAndTheirNote()
    {
        var canceled = TrainingSessionSamples.Published(TrainingId);
        canceled.Status = "Canceled";
        canceled.Cancellation = new TrainingSessionCancellationHttpResponse
        {
            Cause = "VenueUnavailable",
            CanceledAt = new DateTimeOffset(2027, 3, 1, 10, 0, 0, TimeSpan.Zero),
            Note = "The hall was double-booked."
        };
        Reading(canceled);

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, canceled.Id));

        page.WaitForAssertion(() => page.Find(".th-session-canceled-when").TextContent.Trim().Should().StartWith("You canceled it on "));
        page.Find(".th-session-canceled-cause").TextContent.Trim().Should().Be("Cause: Venue unavailable");
        page.Find(".th-session-canceled-note").TextContent.Trim().Should().Be("Your note: The hall was double-booked.");
        page.FindAll(".th-session-cancel, .th-planning-reschedule").Should().BeEmpty();
    }

    /// <summary>A session the system canceled says so, with the cause it recorded and no note.</summary>
    [Fact]
    public void ASessionTheSystemCanceled_SaysSo()
    {
        var canceled = TrainingSessionSamples.Published(TrainingId);
        canceled.Status = "Canceled";
        canceled.Cancellation = new TrainingSessionCancellationHttpResponse
        {
            Cause = "BelowMinimum",
            CanceledAt = new DateTimeOffset(2027, 3, 10, 0, 0, 0, TimeSpan.Zero),
            ByTheSystem = true
        };
        Reading(canceled);

        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, canceled.Id));

        page.WaitForAssertion(() => page.Find(".th-session-canceled-when").TextContent.Trim().Should().StartWith("TrainingHub canceled it on "));
        page.Find(".th-session-canceled-cause").TextContent.Trim().Should().Be("Cause: Minimum number of participants not reached");
        page.FindAll(".th-session-canceled-note").Should().BeEmpty();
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

    /// <summary>A late response cannot expose the previous session's roster on another trainer's route.</summary>
    [Fact]
    public async Task ChangingTheRouteInvalidatesAnEarlierSessionRead()
    {
        var previous = TrainingSessionSamples.Published(TrainingId, seatsTaken: 1);
        var pending = new TaskCompletionSource<SwaggerResponse<TrainingSessionHttpResponse>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _sessions.Setup(client => client.GetTrainingSessionByIdAsync(previous.Id)).Returns(pending.Task);
        var other = Guid.CreateVersion7();
        _sessions.Setup(client => client.GetTrainingSessionByIdAsync(other)).ThrowsAsync(ApiExceptions.NotFound());
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, previous.Id));

        page.Render(parameters => parameters.Add(view => view.TrainingSessionId, other));
        page.WaitForAssertion(() => page.FindAll(".th-session-missing").Should().ContainSingle());
        var renderCount = page.RenderCount;
        await page.InvokeAsync(() => pending.SetResult(TrainingSessionSamples.Read(previous)));
        page.WaitForState(() => page.RenderCount > renderCount);

        page.Find(".th-session-missing").TextContent.Should().Contain("not yours");
        page.FindAll(".th-session-participants-tab, .th-participant-refuse").Should().BeEmpty();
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

    private Mock<IDialogService> DialogAnswering<TDialog>(object? answer)
        where TDialog : Microsoft.AspNetCore.Components.IComponent
    {
        var dialogs = new Mock<IDialogService>();
        var reference = new Mock<IDialogReference>();
        reference
            .Setup(dialog => dialog.Result)
            .Returns(Task.FromResult<DialogResult?>(answer is null ? DialogResult.Cancel() : DialogResult.Ok(answer)));
        dialogs
            .Setup(service => service.ShowAsync<TDialog>(It.IsAny<string>(), It.IsAny<DialogParameters>(), It.IsAny<DialogOptions>()))
            .ReturnsAsync(reference.Object);
        Services.AddSingleton(dialogs.Object);

        return dialogs;
    }

    private async Task<IRenderedComponent<TrainingSession>> DescriptionOfAsync(TrainingSessionHttpResponse session)
    {
        Reading(session);
        var page = Render<TrainingSession>(parameters => parameters.Add(view => view.TrainingSessionId, session.Id));
        page.WaitForAssertion(() => page.FindAll(".th-session-status").Should().ContainSingle());
        await page.InvokeAsync(() => page.FindComponent<MudTabs>().Instance.ActivatePanelAsync(1, false));
        page.WaitForAssertion(() => page.FindAll(".th-description-delivery").Should().ContainSingle());

        return page;
    }

    private TrainingSessionHttpResponse Reading(TrainingSessionHttpResponse session)
    {
        _sessions.Setup(client => client.GetTrainingSessionByIdAsync(session.Id)).ReturnsAsync(TrainingSessionSamples.Read(session));

        return session;
    }
}
