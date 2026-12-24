using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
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
/// The days of a session and the ways to change them, in Brussels time both ways.
/// </summary>
public sealed class SessionPlanningTests : ComponentTest
{
    private readonly Mock<ITrainingSessionClient> _sessions = new();

    /// <summary>Registers the session client, and the one that reads the absences reported for a day.</summary>
    public SessionPlanningTests()
    {
        Services.AddSingleton(_sessions.Object);
        Services.AddSingleton(Mock.Of<IAttendanceClient>());
    }

    /// <summary>
    /// Moving a day opens on its own day and hours as Brussels reads them, and sends them back as
    /// such, on the version the page read.
    /// </summary>
    [Fact]
    public async Task MovingADay_StartsFromItsBrusselsHours_AndSendsThemOnTheVersionRead()
    {
        var session = TrainingSessionSamples.Draft(Guid.CreateVersion7());
        var occurrence = session.Occurrences.Single();
        var dialogs = Render<MudDialogProvider>();
        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Version, "\"v3\"")
            .Add(view => view.Editable, true));

        await planning.InvokeAsync(() => planning.Find(".th-planning-move").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-occurrence-confirm").Should().ContainSingle());
        dialogs.Find(".th-occurrence-confirm").Click();

        planning.WaitForAssertion(() => _sessions.Verify(client => client.ChangeTrainingOccurrenceScheduleAsync(
            session.Id,
            occurrence.Id,
            "\"v3\"",
            It.Is<ChangeTrainingOccurrenceScheduleHttpRequest>(request =>
                request.Day == new DateTimeOffset(2027, 3, 15, 0, 0, 0, TimeSpan.Zero)
                && request.StartsAt == new TimeSpan(9, 0, 0)
                && request.EndsAt == new TimeSpan(12, 0, 0)))));
    }

    /// <summary>A link from a calendar conflict brings just the chosen ticket into view after loading.</summary>
    [Fact]
    public void OpeningACalendarConflict_TargetsOnlyThatOccurrence()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        var anchor = $"occurrence-{session.Occurrences.Last().Id}";
        var scroll = new Mock<IScrollManager>();
        Services.AddSingleton(scroll.Object);
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/sessions/{session.Id}#{anchor}");

        var planning = Render<SessionPlanning>(parameters => parameters.Add(view => view.Session, session));

        planning.FindAll(".th-planning-target").Should().ContainSingle().Which.Id.Should().Be(anchor);
        scroll.Verify(manager => manager.ScrollIntoViewAsync($"#{anchor}", ScrollBehavior.Auto), Times.Once);
    }

    /// <summary>A calendar refusal keeps the original ticket and names the conflict reported by the API.</summary>
    /// <param name="status">The status returned for a trainer or room conflict.</param>
    /// <param name="message">The translated domain error, received after the dialog opened.</param>
    [Theory]
    [InlineData(409, "Allow at least 60 minutes of free time to travel between locations.")]
    [InlineData(409, "The trainer is unavailable during this occurrence.")]
    [InlineData(400, ApiExceptions.RoomUnavailable)]
    public async Task MovingADayOntoAConflict_ShowsTheRefusalAndKeepsTheOriginalTime(int status, string message)
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        session.Delivery!.Place!.RoomCode = "BXL-A";
        var occurrence = session.Occurrences.First();
        session.Occurrences = [occurrence];
        _sessions.Setup(client => client.ChangeTrainingOccurrenceScheduleAsync(
                session.Id, occurrence.Id, "\"v3\"", It.IsAny<ChangeTrainingOccurrenceScheduleHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(status, message));
        var dialogs = Render<MudDialogProvider>();
        var refreshed = 0;
        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Version, "\"v3\"")
            .Add(view => view.Editable, true)
            .Add(view => view.Changed, () => refreshed++));

        await planning.InvokeAsync(() => planning.Find(".th-planning-move").Click());
        dialogs.WaitForAssertion(() => dialogs.Find(".th-hours-travel").TextContent.Should().Contain("60 minutes"));
        await dialogs.InvokeAsync(() => dialogs.FindComponent<MudDatePicker>().Instance.DateChanged.InvokeAsync(new DateTime(2027, 3, 16)));
        dialogs.Find(".th-occurrence-confirm").Click();

        planning.WaitForAssertion(() => Shown().Should().ContainSingle(snackbar => snackbar.Message == message));
        refreshed.Should().Be(1);
        planning.Find(".th-planning-day").Id.Should().Be($"occurrence-{occurrence.Id}");
        planning.Find(".th-day-number").TextContent.Trim().Should().Be("15");
    }

    /// <summary>
    /// Adding a day sends the day and hours the trainer chose, and asks the page to read again.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AddingADay_SendsWhatWasChosen_AndAsksThePageToReadAgain(bool roomAvailable)
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        session.Delivery!.Place!.RoomCode = "BXL-A";
        if (!roomAvailable)
        {
            _sessions.Setup(client => client.PlanTrainingOccurrenceAsync(
                    session.Id, It.IsAny<PlanTrainingOccurrenceHttpRequest>()))
                .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, ApiExceptions.RoomUnavailable));
        }

        var dialogs = new Mock<IDialogService>();
        var reference = new Mock<IDialogReference>();
        reference
            .Setup(dialog => dialog.Result)
            .Returns(Task.FromResult<DialogResult?>(DialogResult.Ok(
                new OccurrenceChoice(new DateTime(2027, 3, 16), new TimeSpan(13, 30, 0), new TimeSpan(17, 0, 0)))));
        dialogs
            .Setup(service => service.ShowAsync<OccurrenceDialog>(It.IsAny<string>(), It.IsAny<DialogParameters>(), It.IsAny<DialogOptions>()))
            .ReturnsAsync(reference.Object);
        Services.AddSingleton(dialogs.Object);
        var changed = 0;
        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Editable, true)
            .Add(view => view.Changed, () => changed++));

        planning.Find(".th-planning-add").TextContent.Trim().Should().Be("Plan an occurrence");
        planning.Find(".th-planning-add").Click();

        planning.WaitForAssertion(() => _sessions.Verify(client => client.PlanTrainingOccurrenceAsync(
            session.Id,
            It.Is<PlanTrainingOccurrenceHttpRequest>(request =>
                request.Day == new DateTimeOffset(2027, 3, 16, 0, 0, 0, TimeSpan.Zero)
                && request.StartsAt == new TimeSpan(13, 30, 0)
                && request.EndsAt == new TimeSpan(17, 0, 0)))));
        changed.Should().Be(1);
        Shown().Should().ContainSingle().Which.Message.Should().Be(
            roomAvailable ? "Occurrence planned." : ApiExceptions.RoomUnavailable);
    }

    /// <summary>Removing a day asks first, then removes it on the version read.</summary>
    [Fact]
    public async Task RemovingADay_AsksFirst_ThenRemovesItOnTheVersionRead()
    {
        var session = TrainingSessionSamples.Draft(Guid.CreateVersion7());
        var dialogs = Render<MudDialogProvider>();
        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Version, "\"v2\"")
            .Add(view => view.Editable, true));

        await planning.InvokeAsync(() => planning.Find(".th-planning-remove").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Remove this occurrence?"));
        dialogs.FindAll("button").Last(button => button.TextContent.Trim() == "Remove").Click();

        planning.WaitForAssertion(() => _sessions.Verify(client => client.RemoveTrainingOccurrenceAsync(
            session.Id, session.Occurrences.Single().Id, "\"v2\"")));
    }

    /// <summary>
    /// A day somebody enrolled for is rescheduled rather than moved: the dialog starts from its
    /// Brussels hours, and the reason and note chosen are sent with the new day.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADaySomebodyEnrolledFor_IsRescheduledWithItsReasonAndNote(bool roomAvailable)
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1);
        session.Delivery!.Place!.RoomCode = "BXL-A";
        var occurrence = session.Occurrences[0];
        if (!roomAvailable)
        {
            _sessions.Setup(client => client.RescheduleTrainingOccurrenceAsync(
                    session.Id, occurrence.Id, It.IsAny<RescheduleTrainingOccurrenceHttpRequest>()))
                .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, ApiExceptions.RoomUnavailable));
        }

        var dialogs = new Mock<IDialogService>();
        var reference = new Mock<IDialogReference>();
        reference
            .Setup(dialog => dialog.Result)
            .Returns(Task.FromResult<DialogResult?>(DialogResult.Ok(
                new RescheduleChoice(new DateTime(2027, 3, 22), new TimeSpan(9, 0, 0), new TimeSpan(12, 0, 0), "Planned", "Moved for the venue."))));
        dialogs
            .Setup(service => service.ShowAsync<RescheduleDialog>(It.IsAny<string>(), It.IsAny<DialogParameters>(), It.IsAny<DialogOptions>()))
            .ReturnsAsync(reference.Object);
        Services.AddSingleton(dialogs.Object);
        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Reschedulable, true));
        planning.FindAll(".th-planning-move, .th-planning-remove, .th-planning-add, .th-planning-repeat").Should().BeEmpty();

        planning.FindAll(".th-planning-reschedule")[0].Click();

        planning.WaitForAssertion(() => _sessions.Verify(client => client.RescheduleTrainingOccurrenceAsync(
            session.Id,
            occurrence.Id,
            It.Is<RescheduleTrainingOccurrenceHttpRequest>(request =>
                request.Day == new DateTimeOffset(2027, 3, 22, 0, 0, 0, TimeSpan.Zero)
                && request.StartsAt == new TimeSpan(9, 0, 0)
                && request.EndsAt == new TimeSpan(12, 0, 0)
                && request.Reason == "Planned"
                && request.Note == "Moved for the venue."))));
        Shown().Should().ContainSingle().Which.Message.Should().Be(
            roomAvailable ? "Occurrence rescheduled." : ApiExceptions.RoomUnavailable);
        dialogs.Verify(service => service.ShowAsync<RescheduleDialog>(
            "Reschedule this occurrence",
            It.Is<DialogParameters>(parameters => parameters.Get<OccurrenceChoice>(nameof(RescheduleDialog.Current))
                == new OccurrenceChoice(new DateTime(2027, 3, 15), new TimeSpan(9, 0, 0), new TimeSpan(12, 0, 0))),
            It.IsAny<DialogOptions>()));
    }

    /// <summary>A day that is over is not rescheduled, so it offers no way to.</summary>
    [Fact]
    public void ADayThatIsOver_OffersNoReschedule()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1);
        session.Occurrences[0].StartsAt = DateTimeOffset.UtcNow.AddDays(-2);
        session.Occurrences[0].EndsAt = DateTimeOffset.UtcNow.AddDays(-2).AddHours(3);

        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Reschedulable, true));

        planning.FindAll(".th-planning-reschedule").Should().ContainSingle();
    }

    /// <summary>
    /// A day keeps its corrections beside it: what it was before, struck through, then why it moved
    /// and when that was recorded, and the trainer's own note.
    /// </summary>
    [Fact]
    public void ARescheduledDay_KeepsItsCorrectionsBesideIt()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1);
        session.Occurrences[0].Reschedules =
        [
            new OccurrenceRescheduleHttpResponse
            {
                PreviousStartsAt = new DateTimeOffset(2027, 3, 8, 8, 0, 0, TimeSpan.Zero),
                PreviousEndsAt = new DateTimeOffset(2027, 3, 8, 11, 0, 0, TimeSpan.Zero),
                StartsAt = TrainingSessionSamples.StartsAt,
                EndsAt = TrainingSessionSamples.StartsAt.AddHours(3),
                Reason = "Unforeseen",
                RescheduledAt = new DateTimeOffset(2027, 3, 7, 18, 0, 0, TimeSpan.Zero),
                Note = "Burst pipe."
            },
            new OccurrenceRescheduleHttpResponse
            {
                PreviousStartsAt = new DateTimeOffset(2027, 3, 1, 8, 0, 0, TimeSpan.Zero),
                PreviousEndsAt = new DateTimeOffset(2027, 3, 1, 11, 0, 0, TimeSpan.Zero),
                StartsAt = new DateTimeOffset(2027, 3, 8, 8, 0, 0, TimeSpan.Zero),
                EndsAt = new DateTimeOffset(2027, 3, 8, 11, 0, 0, TimeSpan.Zero),
                Reason = "Planned",
                RescheduledAt = new DateTimeOffset(2027, 2, 20, 9, 0, 0, TimeSpan.Zero)
            }
        ];

        var planning = Render<SessionPlanning>(parameters => parameters.Add(view => view.Session, session));

        planning.FindAll(".th-reschedule").Should().HaveCount(2);
        planning.FindAll(".th-reschedule-previous")[0].TextContent.Trim().Should().StartWith("Was ").And.EndWith("09:00 – 12:00");
        planning.FindAll(".th-reschedule-reason-text").Select(line => line.TextContent.Trim())
            .Should().SatisfyRespectively(
                first => first.Should().StartWith("Unforeseen move, recorded on "),
                second => second.Should().StartWith("Planned move, recorded on "));
        planning.Find(".th-reschedule-note-text").TextContent.Trim().Should().Be("Your note: Burst pipe.");
    }

    /// <summary>
    /// SES-29. A class held elsewhere shows where it is held, and each place it left with the reason,
    /// the moment and the author, the latest first.
    /// </summary>
    [Fact]
    public void AMovedDay_KeepsItsFormerPlacesBesideIt()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1);
        var moment = new DateTimeOffset(2027, 3, 7, 18, 0, 0, TimeSpan.Zero);
        session.Occurrences[0].VenueChanges =
        [
            Moved(Held("Residence Palace", "Rue de la Loi 155", null, 12), Held(null, "Rue Haute 5", null, 14), "Burst pipe.", null),
            Moved(Held(null, "Rue Haute 5", null, 14), Held("The Annex", "Quai 1", "ANNEX-1", 20), "Too small.", "Grace Hopper")
        ];

        var planning = Render<SessionPlanning>(parameters => parameters.Add(view => view.Session, session));

        planning.Find(".th-venue-now").TextContent.Trim().Should().Be("Held at The Annex, Quai 1, 1000 Brussels (room ANNEX-1). Seats: 20.");
        planning.FindAll(".th-venue-change").Select(change => change.TextContent).Should().SatisfyRespectively(
            latest => latest.Should().Contain("Rue Haute 5, 1000 Brussels").And.Contain("by Grace Hopper").And.Contain("Note: Too small."),
            first => first.Should().Contain("Residence Palace, Rue de la Loi 155, 1000 Brussels").And.Contain("Note: Burst pipe.").And.NotContain(" by "));

        VenueChangeHttpResponse Moved(OccurrenceVenueHttpResponse from, OccurrenceVenueHttpResponse to, string reason, string? author) => new()
        {
            PreviousVenue = from,
            NewVenue = to,
            Reason = reason,
            ChangedAt = moment,
            ChangedBy = author
        };

        static OccurrenceVenueHttpResponse Held(string? name, string street, string? room, int seats) => new()
        {
            Place = new TrainingSessionPlaceHttpResponse { VenueName = name, Street = street, PostalCode = "1000", City = "Brussels", RoomCode = room },
            OnsiteCapacity = seats
        };
    }

    /// <summary>
    /// CAN-09. A class called off leaves the planning and stays below it, with its cause and the
    /// organizers' note, apart from the classes still to come.
    /// </summary>
    [Fact]
    public void ACanceledDay_StaysBelowThePlanningWithItsCause()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1);
        session.CanceledOccurrences =
        [
            new CanceledOccurrenceHttpResponse
            {
                Id = Guid.CreateVersion7(), StartsAt = TrainingSessionSamples.StartsAt.AddDays(7),
                EndsAt = TrainingSessionSamples.StartsAt.AddDays(7).AddHours(3), Cause = "VenueUnavailable",
                CanceledAt = TrainingSessionSamples.StartsAt.AddDays(-3), Note = "Strike"
            }
        ];

        var planning = Render<SessionPlanning>(parameters => parameters.Add(view => view.Session, session));

        planning.FindAll(".th-canceled-occurrence").Should().ContainSingle();
        planning.Find(".th-canceled-occurrence").TextContent.Should().Contain("Venue unavailable").And.Contain("Note: Strike");
    }

    /// <summary>
    /// A published session says, day by day, how full the room is and how many follow remotely:
    /// a seat may change for one day, so the days need not agree (ADR 0142).
    /// </summary>
    [Fact]
    public void APublishedSession_SaysWhoFollowsEachDayFromWhere()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 3);
        session.Occurrences.Last().OnsiteSeatsTaken = 2;
        session.Occurrences.Last().RemoteSeatsTaken = 1;

        var planning = Render<SessionPlanning>(parameters => parameters.Add(view => view.Session, session));

        planning.FindAll(".th-planning-day-seats").Select(line => line.TextContent.Trim())
            .Should().Equal("Seats taken in the room: 3 of 12", "Seats taken in the room: 2 of 12");
        planning.FindAll(".th-planning-day-remote").Select(line => line.TextContent.Trim())
            .Should().Equal("Remote participants: 0", "Remote participants: 1");
    }

    /// <summary>
    /// A day says only the seats its session offers, and a session not on offer says none: a
    /// draft has nobody, and a canceled session no longer seats anybody.
    /// </summary>
    /// <param name="status">Where the session stands.</param>
    /// <param name="mode">How it is delivered.</param>
    /// <param name="roomLines">How many days say how full the room is.</param>
    /// <param name="remoteLines">How many days say how many follow remotely.</param>
    [Theory]
    [InlineData("Published", "Onsite", 2, 0)]
    [InlineData("Published", "Remote", 0, 2)]
    [InlineData("Canceled", "Hybrid", 0, 0)]
    [InlineData("Draft", "Hybrid", 0, 0)]
    public void ADay_SaysOnlyTheSeatsItsSessionOffers(string status, string mode, int roomLines, int remoteLines)
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        session.Status = status;
        session.Delivery!.Mode = mode;
        session.Delivery.OnsiteCapacity = mode == "Remote" ? null : session.Delivery.OnsiteCapacity;
        session.Delivery.RemoteRoom = mode == "Onsite" ? null : session.Delivery.RemoteRoom;

        var planning = Render<SessionPlanning>(parameters => parameters.Add(view => view.Session, session));

        planning.FindAll(".th-planning-day-seats").Should().HaveCount(roomLines);
        planning.FindAll(".th-planning-day-remote").Should().HaveCount(remoteLines);
    }

    /// <summary>
    /// A day awaiting a new date tells its trainer since when, and one read without that instant
    /// still says a new date is pending; a day that kept its date says neither (ENR-56, #310).
    /// </summary>
    [Fact]
    public void ADayAwaitingADate_TellsItsTrainerSinceWhen()
    {
        var postponedAt = new DateTimeOffset(2027, 3, 10, 14, 0, 0, TimeSpan.Zero);
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1);
        session.Occurrences.First().Postponed = true;
        session.Occurrences.First().PostponedAt = postponedAt;

        var planning = Render<SessionPlanning>(parameters => parameters.Add(view => view.Session, session));

        planning.FindAll(".th-planning-postponed").Should().ContainSingle()
            .Which.TextContent.Trim().Should().Be($"Postponed on {SessionTimes.Day(postponedAt)}, new date pending");

        session.Occurrences.First().PostponedAt = null;
        var withoutItsInstant = Render<SessionPlanning>(parameters => parameters.Add(view => view.Session, session));

        withoutItsInstant.FindAll(".th-planning-postponed").Should().ContainSingle()
            .Which.TextContent.Trim().Should().Be("Postponed, new date pending");
    }

    /// <summary>
    /// Nobody has enrolled: a day not yet begun is moved or removed, a day under way moves only by a
    /// reschedule, and a day that is over offers no change.
    /// </summary>
    /// <param name="startsInMinutes">When the first day starts, counted from now.</param>
    /// <param name="edits">How many of the two days are moved and removed.</param>
    /// <param name="reschedules">How many of the two days are rescheduled.</param>
    [Theory]
    [InlineData(30, 2, 0)]
    [InlineData(-30, 1, 1)]
    [InlineData(-300, 1, 0)]
    public void ADayNobodyEnrolledFor_OffersWhatItsStartStillAllows(int startsInMinutes, int edits, int reschedules)
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        var start = DateTimeOffset.UtcNow.AddMinutes(startsInMinutes);
        session.Occurrences[0].StartsAt = start;
        session.Occurrences[0].EndsAt = start.AddHours(3);
        session.Occurrences[1].StartsAt = start.AddDays(7);
        session.Occurrences[1].EndsAt = start.AddDays(7).AddHours(3);

        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Editable, true));

        planning.FindAll(".th-planning-move").Should().HaveCount(edits);
        planning.FindAll(".th-planning-remove").Should().HaveCount(edits);
        planning.FindAll(".th-planning-reschedule").Should().HaveCount(reschedules);
    }

    /// <summary>A day that began and was then rescheduled has begun: it moves again only by a reschedule.</summary>
    [Fact]
    public void ADayRescheduledWhileUnderWay_OffersAnotherRescheduleOnly()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        var day = session.Occurrences[0];
        session.Occurrences = [day];
        var now = DateTimeOffset.UtcNow;
        day.StartsAt = now.AddDays(7);
        day.EndsAt = now.AddDays(7).AddHours(3);
        day.Reschedules = [new OccurrenceRescheduleHttpResponse
        {
            PreviousStartsAt = now.AddHours(-2),
            PreviousEndsAt = now.AddHours(1),
            RescheduledAt = now.AddHours(-1),
            Reason = "Unforeseen"
        }];

        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Editable, true));

        planning.FindAll(".th-planning-reschedule").Should().ContainSingle();
        planning.FindAll(".th-planning-move, .th-planning-remove").Should().BeEmpty();
    }

    /// <summary>
    /// ENR-83. A guest opens the reschedule of the occurrences their trainer teaches. One given to a
    /// colleague, or awaiting one, is refused by the server, unless it has lost its date.
    /// </summary>
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    public void WithAGuest_ADayIsRescheduledOnlyWhereTheServerAcceptsIt(bool taughtByItsTrainer, bool postponed, bool offered) =>
        OffersToRescheduleTheSecondDay(TrainingSessionSamples.WithAGuest(Guid.CreateVersion7()), taughtByItsTrainer, postponed)
            .Should().Be(offered);

    /// <summary>
    /// RES-01. The same holds once somebody enrolled, and while a replacement holds a session nobody joined.
    /// </summary>
    /// <param name="enrolled">Whether somebody enrolled, rather than a replacement holding the session.</param>
    /// <param name="taughtByItsTrainer">Whether the session's trainer teaches the second day.</param>
    /// <param name="postponed">Whether the second day awaits a new date.</param>
    /// <param name="offered">Whether the second day is rescheduled from here.</param>
    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(true, false, true, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, false, false)]
    [InlineData(false, false, true, true)]
    public void ADay_IsRescheduledOnlyByTheTrainerWhoTeachesIt(
        bool enrolled, bool taughtByItsTrainer, bool postponed, bool offered)
    {
        var session = TrainingSessionSamples.Upcoming(Guid.CreateVersion7());
        session.EnrollmentHasBegun = enrolled;
        session.HeldByAReplacement = !enrolled;

        OffersToRescheduleTheSecondDay(session, taughtByItsTrainer, postponed).Should().Be(offered);
    }

    // Whether the second day of a session is rescheduled from here, beside a first one always taught by its trainer.
    private bool OffersToRescheduleTheSecondDay(TrainingSessionHttpResponse session, bool taughtByItsTrainer, bool postponed)
    {
        var other = session.Occurrences[1];
        other.AssignedToOwner = taughtByItsTrainer;
        other.Postponed = postponed;

        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Reschedulable, true));

        planning.FindAll($"#occurrence-{session.Occurrences[0].Id} .th-planning-reschedule").Should().ContainSingle();
        return planning.FindAll($"#occurrence-{other.Id} .th-planning-reschedule").Count > 0;
    }

    /// <summary>
    /// SES-35. A day whose colleague declined holds nothing while nobody enrolled: it is still moved or
    /// removed, which gives it back to its trainer.
    /// </summary>
    [Fact]
    public void ADayItsColleagueDeclined_IsStillMovedAndRemoved()
    {
        var session = TrainingSessionSamples.Upcoming(Guid.CreateVersion7());
        session.Occurrences[0].AssignedToOwner = false;

        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Editable, true));

        planning.FindAll(".th-planning-move").Should().HaveCount(2);
        planning.FindAll(".th-planning-remove").Should().HaveCount(2);
        planning.FindAll(".th-planning-reschedule").Should().BeEmpty();
    }

    /// <summary>A session read only shows its days and offers no way to change them.</summary>
    [Fact]
    public void AFrozenSession_ShowsItsDaysOnly()
    {
        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1))
            .Add(view => view.Editable, false));

        planning.FindAll(".th-planning-day").Should().HaveCount(2);
        planning.FindAll(".th-planning-move, .th-planning-remove, .th-planning-add, .th-planning-repeat").Should().BeEmpty();
    }
}
