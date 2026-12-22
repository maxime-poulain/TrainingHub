using System.Globalization;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Sessions;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages.Sessions;

/// <summary>The attendance sheet as reached from a trainer's planning, using the generated clients.</summary>
public sealed class AttendanceSheetPageTests : ComponentTest
{
    private readonly TrainingSessionHttpResponse _session = TrainingSessionSamples.Published(Guid.CreateVersion7());
    private readonly Mock<IAttendanceClient> _attendance = new();
    private readonly TrainingOccurrenceHttpResponse _day;
    private readonly AttendanceEntryHttpResponse _entry = new()
    {
        EnrollmentId = Guid.CreateVersion7(),
        Firstname = "Ada",
        Lastname = "Lovelace",
        Seat = "Remote",
        Mark = "NotRecorded"
    };

    /// <summary>One finished occurrence and one future occurrence, relative to the test run.</summary>
    public AttendanceSheetPageTests()
    {
        _day = _session.Occurrences[0];
        _day.StartsAt = DateTimeOffset.UtcNow.AddHours(-2);
        _day.EndsAt = DateTimeOffset.UtcNow.AddHours(-1);
        _session.Occurrences[1].StartsAt = DateTimeOffset.UtcNow.AddDays(1);
        _session.Occurrences[1].EndsAt = DateTimeOffset.UtcNow.AddDays(1).AddHours(1);
        var sessions = new Mock<ITrainingSessionClient>();
        sessions.Setup(client => client.GetTrainingSessionByIdAsync(_session.Id))
            .ReturnsAsync(TrainingSessionSamples.Read(_session));
        var trainings = new Mock<ITrainingClient>();
        trainings.Setup(client => client.GetTrainingByIdAsync(_session.TrainingId))
            .ReturnsAsync(TrainingSessionSamples.Training(_session.TrainingId, "Software design"));
        Services.AddSingleton(trainings.Object);
        Services.AddSingleton(sessions.Object);
        Services.AddSingleton(_attendance.Object);
    }

    /// <summary>Planning offers only started occurrences. A direct link cannot open a future sheet.</summary>
    [Fact]
    public void PlanningOffersOnlyDaysThatHaveBegun()
    {
        var planning = Render<SessionPlanning>(parameters => parameters.Add(view => view.Session, _session));
        planning.FindAll(".th-planning-attendance").Should().ContainSingle()
            .Which.GetAttribute("href").Should().Be($"/sessions/{_session.Id}/attendance/{_day.Id}");

        var page = Page(_session.Occurrences[1].Id);
        page.FindAll(".th-attendance-unavailable").Should().ContainSingle();
        _attendance.VerifyNoOtherCalls();
    }

    /// <summary>A trainer can attest two occurrences on Monday independently.</summary>
    [Theory]
    [InlineData("en", "Occurrence given", "Occurrence not given")]
    [InlineData("fr", "Séance dispensée", "Séance non dispensée")]
    [InlineData("ru", "Занятие проведено", "Занятие не состоялось")]
    public void TwoOccurrencesOnTheSameDateHaveSeparateAttendanceSheets(string culture, string given, string notGiven)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            _day.StartsAt = new DateTimeOffset(2025, 3, 17, 8, 0, 0, TimeSpan.Zero);
            _day.EndsAt = _day.StartsAt.AddHours(3);
            var afternoon = _session.Occurrences[1];
            afternoon.StartsAt = _day.StartsAt.AddHours(5);
            afternoon.EndsAt = afternoon.StartsAt.AddHours(3);
            Read(Sheet("Given"));
            _attendance.Setup(client => client.GetAttendanceSheetAsync(_session.Id, afternoon.Id))
                .ReturnsAsync(SheetFor(afternoon, "NotGiven"));

            var planning = Render<SessionPlanning>(parameters => parameters.Add(view => view.Session, _session));
            planning.FindAll(".th-planning-attendance").Select(link => link.GetAttribute("href")).Should().Equal(
                $"/sessions/{_session.Id}/attendance/{_day.Id}",
                $"/sessions/{_session.Id}/attendance/{afternoon.Id}");

            var page = Page();
            page.Find(".th-day-hours").TextContent.Should().Contain(SessionTimes.Time(_day.StartsAt));
            page.Find(".th-attendance-outcome").TextContent.Should().Contain(given);

            page.Render(parameters => parameters
                .Add(view => view.TrainingSessionId, _session.Id)
                .Add(view => view.TrainingOccurrenceId, afternoon.Id));
            page.Find(".th-day-hours").TextContent.Should().Contain(SessionTimes.Time(afternoon.StartsAt));
            page.Find(".th-attendance-outcome").TextContent.Should().Contain(notGiven);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>The missed slot remains available for planning and never opens a sheet.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UndatedPostponement_OffersAReplacementDateWithoutOpeningAttendance(bool enrolled)
    {
        _day.Postponed = true;
        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, _session)
            .Add(view => view.Editable, !enrolled)
            .Add(view => view.Reschedulable, enrolled));

        planning.FindAll(".th-planning-reschedule").Should().HaveCount(enrolled ? 2 : 1);
        planning.FindAll(".th-planning-attendance").Should().BeEmpty();

        var start = _day.StartsAt;
        _day.Postponed = false;
        _day.Reschedules = [new OccurrenceRescheduleHttpResponse
        {
            PreviousStartsAt = start,
            PostponedAt = start.AddDays(-1),
            RescheduledAt = start.AddHours(1)
        }];
        _day.StartsAt = DateTimeOffset.UtcNow.AddDays(2);
        _day.EndsAt = _day.StartsAt.AddHours(1);
        Page().FindAll(".th-attendance-unavailable").Should().ContainSingle();
        _attendance.VerifyNoOtherCalls();
    }

    /// <summary>Only the original start of a sitting that actually began matters at cancellation.</summary>
    [Fact]
    public void CancellationDuringASittingKeepsTheSheetAfterAMove()
    {
        var start = _day.StartsAt;
        _session.Status = "Canceled";
        _session.Cancellation = new TrainingSessionCancellationHttpResponse { CanceledAt = start };
        _day.Reschedules = [new OccurrenceRescheduleHttpResponse { PreviousStartsAt = start, RescheduledAt = start }];
        _day.StartsAt = DateTimeOffset.UtcNow.AddDays(1);
        _day.EndsAt = _day.StartsAt.AddHours(1);
        var sheet = Sheet("Interrupted");
        Read(sheet);

        var page = Page();

        page.Find(".th-attendance-outcome").TextContent.Should().Contain("Occurrence interrupted");
        page.FindAll(".th-mark-Present").Should().BeEmpty();
        _attendance.Verify(client => client.OpenAttendanceSheetAsync(_session.Id, _day.Id), Times.Never);
        _session.Cancellation.CanceledAt = start.AddTicks(-1);
        AttendanceAccess.HasBegun(_session, _day, DateTimeOffset.UtcNow).Should().BeFalse();
    }

    /// <summary>A read does not create the sheet. The explicit opening rereads the new roster.</summary>
    [Fact]
    public void OpenReadsTheSeatOfTheDay()
    {
        _attendance.SetupSequence(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id))
            .ThrowsAsync(ApiExceptions.NotFound()).ReturnsAsync(Sheet());
        var page = Page();
        _attendance.Verify(client => client.OpenAttendanceSheetAsync(_session.Id, _day.Id), Times.Never);

        page.Find(".th-attendance-open").Click();

        page.WaitForAssertion(() => page.Find(".th-attendance-name").TextContent.Should().Be("Ada Lovelace"));
        page.Find(".th-attendance-row").TextContent.Should().Contain("Remote");
        page.Find(".th-attendance-mark").TextContent.Should().Be("Not recorded");
        page.FindAll(".th-observation-add, .th-corrections-toggle, .th-observations-toggle").Should().BeEmpty();
        _attendance.Verify(client => client.OpenAttendanceSheetAsync(_session.Id, _day.Id), Times.Once);
    }

    /// <summary>The trainer can change a mark during the day without settling it.</summary>
    [Theory]
    [InlineData("Present")]
    [InlineData("Late")]
    [InlineData("Absent")]
    public void AnOngoingDaySavesOneMarkAtATime(string mark)
    {
        _day.EndsAt = DateTimeOffset.UtcNow.AddHours(1);
        _entry.Firstname = _entry.Lastname = null;
        _entry.Seat = "Onsite";
        _entry.Mark = mark == "Present" ? "Late" : "Present";
        Read(Sheet());
        _attendance.Setup(client => client.RecordAttendanceMarkAsync(_session.Id, _day.Id, _entry.EnrollmentId,
                It.Is<RecordAttendanceMarkHttpRequest>(body => body.Mark == mark)))
            .Callback(() => _entry.Mark = mark)
            .Returns(Task.CompletedTask);
        var page = Page();

        page.Find(".th-mark-" + mark).Click();

        page.WaitForAssertion(() => page.Find(".th-attendance-mark").TextContent.Should().Be(mark));
        page.Find(".th-attendance-row").TextContent.Should().Contain("On site").And.Contain("A member");
        page.FindAll(".th-attendance-settlement").Should().BeEmpty();
        _attendance.Verify(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id), Times.Exactly(2));
    }

    /// <summary>Unmarked participants remain unknown when the trainer confirms delivery.</summary>
    [Fact]
    public void ClosingWarnsAboutMissingMarksWithoutAssigningAbsences()
    {
        _attendance.SetupSequence(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id))
            .ReturnsAsync(Sheet()).ReturnsAsync(Sheet("Given"));
        var page = Page();
        page.Find(".th-attendance-close").Click();
        page.Find(".th-attendance-warning").TextContent.Should().Contain("Unrecorded marks: 1");
        page.Find(".th-attendance-cancel").Click();
        _attendance.Verify(client => client.CloseAttendanceSheetAsync(_session.Id, _day.Id), Times.Never);

        page.Find(".th-attendance-close").Click();
        page.Find(".th-attendance-confirm").Click();

        page.WaitForAssertion(() => page.Find(".th-attendance-outcome").TextContent.Should().Contain("Occurrence given"));
        page.Find(".th-attendance-mark").TextContent.Should().Be("Not recorded");
        _attendance.Verify(client => client.CloseAttendanceSheetAsync(_session.Id, _day.Id), Times.Once);
        _attendance.Verify(client => client.RecordAttendanceMarkAsync(It.IsAny<Guid>(), It.IsAny<Guid>(),
            It.IsAny<Guid>(), It.IsAny<RecordAttendanceMarkHttpRequest>()), Times.Never);
    }

    /// <summary>A declaration requires a reason. The optional note belongs to the trainer.</summary>
    [Theory]
    [InlineData("TrainerUnavailable", "  ", null)]
    [InlineData("VenueUnavailable", " Closed ", "Closed")]
    [InlineData("Other", "Reason", "Reason")]
    public async Task DeclaringADayNotGivenRequiresACause(string cause, string input, string? expected)
    {
        var outcome = Sheet("NotGiven");
        outcome.Outcome!.Cause = cause;
        outcome.Outcome.Note = expected;
        _attendance.SetupSequence(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id))
            .ReturnsAsync(Sheet()).ReturnsAsync(outcome);
        var page = Page();
        page.Find(".th-attendance-declare").Click();
        page.Find(".th-attendance-confirm").HasAttribute("disabled").Should().BeTrue();
        await page.InvokeAsync(() => page.FindComponent<MudSelect<string>>().Instance.ValueChanged.InvokeAsync(cause));
        await page.InvokeAsync(() => page.FindComponent<MudTextField<string>>().Instance.ValueChanged.InvokeAsync(input));

        page.Find(".th-attendance-confirm").Click();

        page.WaitForAssertion(() => page.Find(".th-attendance-outcome").TextContent.Should().Contain("Occurrence not given"));
        _attendance.Verify(client => client.DeclareDayNotGivenAsync(_session.Id, _day.Id,
            It.Is<DeclareDayNotGivenHttpRequest>(body => body.Cause == cause && body.Note == expected)), Times.Once);
        if (expected is not null)
        {
            page.Find(".th-attendance-note").TextContent.Should().Contain(expected);
        }
    }

    /// <summary>Once recorded, a result can only be read. Marks follow their own policy.</summary>
    [Theory]
    [InlineData("Given", "Occurrence given")]
    [InlineData("NotGiven", "Occurrence not given")]
    [InlineData("Interrupted", "Occurrence interrupted")]
    [InlineData("PresumedGiven", "Occurrence presumed given")]
    public void AnOutcomeIsNeverOfferedForChange(string kind, string wording)
    {
        Read(Sheet(kind));
        var page = Page();

        page.Find(".th-attendance-outcome").TextContent.Should().Contain(wording);
        page.FindAll(".th-attendance-settlement").Should().BeEmpty();
        page.FindAll(".th-mark-Late").Count.Should().Be(kind == "Given" ? 1 : 0);
    }

    /// <summary>The register displays the current private prompt once and removes it on refresh.</summary>
    [Fact]
    public void CorrectingAnAbsenceClearsTheSupportPrompt()
    {
        _entry.Mark = "Absent";
        _entry.OfferSupport = true;
        var corrected = Sheet("Given");
        corrected.Entries = [new AttendanceEntryHttpResponse
        {
            EnrollmentId = _entry.EnrollmentId,
            Firstname = _entry.Firstname,
            Lastname = _entry.Lastname,
            Seat = _entry.Seat,
            Mark = "Late"
        }];
        _attendance.SetupSequence(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id))
            .ReturnsAsync(Sheet("Given")).ReturnsAsync(corrected);
        var page = Page();
        page.FindAll(".th-offer-support").Should().ContainSingle();

        page.Find(".th-mark-Late").Click();

        page.WaitForAssertion(() => page.FindAll(".th-offer-support").Should().BeEmpty());
        page.Find(".th-attendance-mark").TextContent.Should().Contain("Late");
    }

    /// <summary>An open history stays with its enrollment if rows move during a correction.</summary>
    [Fact]
    public void CorrectingAMarkReloadsTheHistoryForThatEnrollment()
    {
        _entry.Mark = "Late";
        _entry.Corrections = [Correction("Absent", "Late", _day.StartsAt)];
        var other = new AttendanceEntryHttpResponse
        {
            EnrollmentId = Guid.CreateVersion7(),
            Firstname = "Grace",
            Lastname = "Hopper",
            Seat = "Remote",
            Mark = "Absent",
            Corrections = [Correction("Present", "Absent", _day.StartsAt)]
        };
        var first = Sheet();
        first.Entries.Add(other);
        var second = Sheet();
        second.Entries = [other, new AttendanceEntryHttpResponse
        {
            EnrollmentId = _entry.EnrollmentId,
            Firstname = _entry.Firstname,
            Lastname = _entry.Lastname,
            Seat = _entry.Seat,
            Mark = "Present",
            Corrections = [.. _entry.Corrections, Correction("Late", "Present", _day.EndsAt)]
        }];
        _attendance.SetupSequence(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id))
            .ReturnsAsync(first).ReturnsAsync(second);
        var page = Page();
        page.Find(".th-corrections-toggle").Click();

        page.Find(".th-mark-Present").Click();

        page.WaitForAssertion(() => page.FindAll(".th-attendance-correction").Count.Should().Be(2));
        var histories = page.FindAll(".th-attendance-history");
        histories[0].GetAttribute("aria-label").Should().Be("Grace Hopper");
        histories[0].TextContent.Should().NotContain("From");
        histories[1].GetAttribute("aria-label").Should().Be("Ada Lovelace");
        histories[1].TextContent.Should().Contain("From “Late” to “Present”");
        _attendance.Verify(client => client.RecordAttendanceMarkAsync(_session.Id, _day.Id, _entry.EnrollmentId,
            It.Is<RecordAttendanceMarkHttpRequest>(request => request.Mark == "Present")), Times.Once);
    }

    /// <summary>Completion preserves the occurrence deadline. Private observations need no grade.</summary>
    [Theory]
    [InlineData("Absent")]
    [InlineData("Late")]
    [InlineData("Present")]
    public async Task PrivateObservationsAreIndependentOfGrades(string mark)
    {
        _session.Status = "Completed";
        _entry.Mark = mark;
        var sheet = Sheet("Given");
        var updated = Sheet("Given");
        const string text = "Did not contact reception.";
        updated.Entries = [new AttendanceEntryHttpResponse
        {
            EnrollmentId = _entry.EnrollmentId,
            Firstname = _entry.Firstname,
            Lastname = _entry.Lastname,
            Mark = mark,
            Seat = _entry.Seat,
            Observations = [new AttendanceObservationHttpResponse { Text = text, RecordedAt = _day.EndsAt }]
        }];
        _attendance.SetupSequence(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id))
            .ReturnsAsync(sheet).ReturnsAsync(updated);
        var page = Page();
        page.Find(".th-attendance-deadline").TextContent.Should().Contain(SessionTimes.Day(sheet.RecordingClosesAt))
            .And.Contain(SessionTimes.Time(sheet.RecordingClosesAt));

        page.Find(".th-observation-add").Click();
        page.Find(".th-attendance-history").TextContent.Should().Contain("Private observation about Ada Lovelace");
        await TypeObservationAsync(page, "  ");
        page.Find(".th-observation-save").HasAttribute("disabled").Should().BeTrue();
        page.Find(".th-observation-cancel").Click();
        page.FindAll(".th-observation-input").Should().BeEmpty();

        page.Find(".th-observation-add").Click();
        await TypeObservationAsync(page, $"  {text}  ");
        page.Find(".th-observation-save").Click();

        page.WaitForAssertion(() => page.Find(".th-observation-text").TextContent.Should().Be(text));
        page.FindAll(".th-observation-input").Should().BeEmpty();
        page.Find(".th-observations-toggle").Click();
        page.FindAll(".th-attendance-observation").Should().BeEmpty();
        page.Find(".th-attendance-mark").TextContent.Should().Be(mark);
        page.Find(".th-observation-add").Click();
        await TypeObservationAsync(page, text);
        page.Find(".th-observation-save").HasAttribute("disabled").Should().BeTrue();
        _attendance.Verify(client => client.RecordAttendanceObservationAsync(_session.Id, _day.Id, _entry.EnrollmentId,
            It.Is<RecordAttendanceObservationHttpRequest>(body => body.Text == text)), Times.Once);
    }

    /// <summary>History remains readable after the deadline and during suspension.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReadOnlyHistoryShowsBothMarksAndTheAuthorsRole(bool suspended)
    {
        _entry.Mark = "Late";
        _entry.Corrections =
        [
            Correction("Present", "Absent", _day.StartsAt),
            Correction("Absent", "Late", _day.EndsAt)
        ];
        _entry.Observations = [new AttendanceObservationHttpResponse { Text = "Called ahead.", RecordedAt = _day.EndsAt }];
        var sheet = Sheet("Given");
        if (suspended)
        {
            Standing.Setup(source => source.GetAsync()).ReturnsAsync(new TrainerStanding(true, "Paused"));
        }
        else
        {
            // The page can outlive a response whose permission was true at read time.
            sheet.RecordingClosesAt = DateTimeOffset.UtcNow.AddSeconds(-1);
        }

        Read(sheet);
        var page = Page();
        page.FindAll(".th-attendance-deadline, .th-mark-Present, .th-observation-add").Should().BeEmpty();
        page.FindAll(".th-attendance-correction, .th-attendance-observation").Should().BeEmpty();
        page.Find(".th-corrections-toggle").GetAttribute("aria-expanded").Should().Be("false");

        page.Find(".th-corrections-toggle").Click();
        page.Find(".th-observations-toggle").Click();

        var changes = page.FindAll(".th-attendance-correction");
        changes.Count.Should().Be(2);
        changes[0].TextContent.Should().Contain("From “Present” to “Absent”").And.Contain("Trainer")
            .And.Contain(SessionTimes.Time(_day.StartsAt));
        changes[1].TextContent.Should().Contain("From “Absent” to “Late”").And.Contain(SessionTimes.Time(_day.EndsAt));
        page.Find(".th-corrections-toggle").GetAttribute("aria-expanded").Should().Be("true");
        page.Find(".th-observation-text").TextContent.Should().Be("Called ahead.");
        page.Find(".th-corrections-toggle").Click();
        page.FindAll(".th-attendance-correction").Should().BeEmpty();
    }

    /// <summary>A stale editor cannot retry after the server reports the cutoff.</summary>
    [Fact]
    public async Task LateObservationReloadsTheLockedSheet()
    {
        _entry.Mark = "Absent";
        var locked = Sheet("Given");
        locked.CanRecord = false;
        _attendance.SetupSequence(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id))
            .ReturnsAsync(Sheet("Given")).ReturnsAsync(locked);
        _attendance.Setup(client => client.RecordAttendanceObservationAsync(_session.Id, _day.Id, _entry.EnrollmentId,
            It.IsAny<RecordAttendanceObservationHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, "The deadline has passed."));
        var page = Page();
        page.Find(".th-observation-add").Click();
        await TypeObservationAsync(page, "Called the center.");

        page.Find(".th-observation-save").Click();

        page.WaitForAssertion(() => page.Find(".th-attendance-error").TextContent.Should().Contain("The deadline has passed."));
        page.FindAll(".th-attendance-locked").Should().ContainSingle();
        page.FindAll(".th-observation-add, .th-observation-save, .th-mark-Late").Should().BeEmpty();
    }

    /// <summary>An administrative correction locks the mark while observations remain available.</summary>
    [Fact]
    public void AdministrativeCorrectionLeavesOnlyTheObservationEditor()
    {
        _entry.Mark = "Absent";
        _entry.IsMarkLocked = true;
        var correction = Correction("Late", "Absent", _day.EndsAt);
        correction.AuthorRole = "Administrator";
        _entry.Corrections = [correction];
        Read(Sheet("Given"));

        var page = Page();
        page.FindAll(".th-mark-locked").Should().ContainSingle();
        page.FindAll(".th-mark-Late, .th-mark-Present, .th-mark-Absent").Should().BeEmpty();
        page.FindAll(".th-observation-add").Should().ContainSingle();
        page.Find(".th-corrections-toggle").Click();
        page.Find(".th-attendance-correction").TextContent.Should().Contain("Administrator");
    }

    private static AttendanceCorrectionHttpResponse Correction(string before, string after, DateTimeOffset instant) =>
        new() { PreviousMark = before, NewMark = after, AuthorRole = "Trainer", CorrectedAt = instant };

    private static Task TypeObservationAsync(IRenderedComponent<AttendanceSheetPage> page, string text) =>
        page.InvokeAsync(() => page.FindComponent<MudTextField<string>>().Instance.ValueChanged.InvokeAsync(text));

    /// <summary>A suspended trainer can read an existing roster but can never create one.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SuspensionAllowsReadingOnly(bool exists)
    {
        Standing.Setup(source => source.GetAsync()).ReturnsAsync(new TrainerStanding(true, "Paused"));
        if (exists)
        {
            Read(Sheet());
        }
        else
        {
            _attendance.Setup(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id)).ThrowsAsync(ApiExceptions.NotFound());
        }

        var page = Page();

        page.FindAll(".th-attendance-readonly").Should().ContainSingle();
        page.FindAll(".th-attendance-row").Count.Should().Be(exists ? 1 : 0);
        page.FindAll(".th-attendance-open, .th-attendance-settlement, .th-mark-Late").Should().BeEmpty();
        _attendance.Verify(client => client.OpenAttendanceSheetAsync(_session.Id, _day.Id), Times.Never);
    }

    /// <summary>A suspension during roll call takes effect even if the page was already open.</summary>
    [Fact]
    public void RefusedMarkRefreshesStandingAndLocksTheSheet()
    {
        Read(Sheet());
        Standing.Setup(source => source.RefreshAsync()).ReturnsAsync(new TrainerStanding(true, "Paused"));
        _attendance.Setup(client => client.RecordAttendanceMarkAsync(_session.Id, _day.Id, _entry.EnrollmentId,
                It.IsAny<RecordAttendanceMarkHttpRequest>()))
            .ThrowsAsync(ApiExceptions.Bare(403));
        var page = Page();

        page.Find(".th-mark-Present").Click();

        page.WaitForAssertion(() => page.FindAll(".th-attendance-readonly").Should().ContainSingle());
        page.FindAll(".th-mark-Present, .th-attendance-settlement").Should().BeEmpty();
        page.Find(".th-attendance-mark").TextContent.Should().Be("Not recorded");
        Standing.Verify(source => source.RefreshAsync(), Times.Once);
    }

    /// <summary>Cancellation at the end leaves the day open for attestation, without backfilling missing sheets.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CancellationAtTheEndKeepsOnlyExistingSheets(bool exists)
    {
        _session.Status = "Canceled";
        _session.Cancellation = new TrainingSessionCancellationHttpResponse { CanceledAt = _day.EndsAt };
        if (exists)
        {
            Read(Sheet());
        }
        else
        {
            _attendance.Setup(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id)).ThrowsAsync(ApiExceptions.NotFound());
        }

        var page = Page();

        page.FindAll(".th-attendance-close").Count.Should().Be(exists ? 1 : 0);
        page.FindAll(".th-attendance-open").Should().BeEmpty();
        _attendance.Verify(client => client.OpenAttendanceSheetAsync(_session.Id, _day.Id), Times.Never);
    }

    /// <summary>Changing the route while a read is pending keeps the new day's data isolated.</summary>
    [Fact]
    public async Task NavigatingToAnotherDayReplacesThePendingSheet()
    {
        var pending = new TaskCompletionSource<AttendanceSheetHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _attendance.Setup(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id)).Returns(pending.Task);
        var next = _session.Occurrences[1];
        next.StartsAt = _day.StartsAt.AddDays(-1);
        next.EndsAt = _day.EndsAt.AddDays(-1);
        var sheet = SheetFor(next, "Given");
        sheet.Entries = [];
        _attendance.Setup(client => client.GetAttendanceSheetAsync(_session.Id, next.Id)).ReturnsAsync(sheet);
        var page = Page();
        page.FindAll(".th-attendance-busy").Should().ContainSingle();

        page.Render(parameters => parameters
            .Add(view => view.TrainingSessionId, _session.Id)
            .Add(view => view.TrainingOccurrenceId, next.Id));
        page.WaitForAssertion(() => page.FindAll(".th-attendance-empty").Should().ContainSingle());
        await page.InvokeAsync(() => pending.SetResult(Sheet("Interrupted")));

        page.Find(".th-attendance-outcome").TextContent.Should().Contain("Occurrence given");
        page.FindAll(".th-attendance-row").Should().BeEmpty();
    }

    /// <summary>When the worker wins a race the trainer sees the new outcome and the refusal.</summary>
    [Fact]
    public void AConflictReloadsThePresumedOutcome()
    {
        _attendance.SetupSequence(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id))
            .ReturnsAsync(Sheet()).ReturnsAsync(Sheet("PresumedGiven"));
        _attendance.Setup(client => client.CloseAttendanceSheetAsync(_session.Id, _day.Id))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(409, "Already settled."));
        var page = Page();
        page.Find(".th-attendance-close").Click();
        page.Find(".th-attendance-confirm").Click();

        page.WaitForAssertion(() => page.Find(".th-attendance-error").TextContent.Should().Contain("Already settled."));
        page.Find(".th-attendance-outcome").TextContent.Should().Contain("Occurrence presumed given");
        page.FindAll(".th-attendance-close").Should().BeEmpty();
    }

    /// <summary>ATT-33. Whoever is on break is named beside the roll call, counted apart, with no mark to take.</summary>
    [Theory]
    [InlineData("en", true, "On break from the session: 2")]
    [InlineData("fr", true, "En pause dans la session : 2")]
    [InlineData("ru", false, "Перерыв в обучении: 2")]
    public void ParticipantsOnBreak_AreNamedWithoutAMarkToTake(string culture, bool someoneExpected, string heading)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var sheet = Sheet();
            sheet.Entries = someoneExpected ? [_entry] : [];
            sheet.OnBreak =
            [
                new ParticipantOnBreakHttpResponse { EnrollmentId = Guid.CreateVersion7(), Firstname = "Grace", Lastname = "Hopper" },
                new ParticipantOnBreakHttpResponse { EnrollmentId = Guid.CreateVersion7() }
            ];
            Read(sheet);

            var page = Page();

            var onBreak = page.Find(".th-attendance-on-break");
            onBreak.TextContent.Should().Contain(heading);
            onBreak.QuerySelectorAll("li").Should().HaveCount(2);
            onBreak.QuerySelector("li")!.TextContent.Trim().Should().Be("Grace Hopper");
            onBreak.QuerySelectorAll("button").Should().BeEmpty();
            page.FindAll(".th-attendance-row").Should().HaveCount(someoneExpected ? 1 : 0);
            page.FindAll(".th-attendance-empty").Should().HaveCount(someoneExpected ? 0 : 1);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>ATT-34, ATT-37. A guest is named as one, marked like anybody else and announced as never graded here.</summary>
    [Theory]
    [InlineData("en", "Guest", "never graded here")]
    [InlineData("fr", "Invité", "sans évaluation ici")]
    [InlineData("ru", "Гость", "оценка не ставится")]
    public void AGuest_IsNamedAsOne_AndMarkedLikeAnybodyElse(string culture, string guest, string ungraded)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var sheet = Sheet();
            var visitor = new AttendanceEntryHttpResponse
            {
                EnrollmentId = Guid.CreateVersion7(),
                Firstname = "Grace",
                Lastname = "Hopper",
                Seat = "Onsite",
                Mark = "NotRecorded",
                IsGuest = true
            };
            sheet.Entries = [_entry, visitor];
            Read(sheet);

            var rows = Page().FindAll(".th-attendance-row");

            rows[0].QuerySelectorAll(".th-attendance-guest").Should().BeEmpty();
            rows[1].QuerySelector(".th-attendance-guest")!.TextContent.Trim().Should().Be(guest);
            rows[1].QuerySelector(".th-attendance-guest-note")!.TextContent.Should().Contain(ungraded);
            rows[1].QuerySelectorAll("button").Should().HaveCount(3);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>With everyone on break, the sheet says nobody is expected rather than that nobody enrolled.</summary>
    [Fact]
    public void WithEveryoneOnBreak_NobodyIsExpected()
    {
        var sheet = Sheet();
        sheet.Entries = [];
        sheet.OnBreak = [new ParticipantOnBreakHttpResponse { EnrollmentId = Guid.CreateVersion7(), Firstname = "Grace" }];
        Read(sheet);

        Page().Find(".th-attendance-empty").TextContent.Trim().Should().Be("Nobody is expected at this class.");
    }

    /// <summary>Retry a failed read without creating any entries.</summary>
    [Fact]
    public void FailedReadCanBeRetriedOnAnEmptySheet()
    {
        var sheet = Sheet();
        sheet.Entries = [];
        _attendance.SetupSequence(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id))
            .ThrowsAsync(ApiExceptions.Unreachable()).ReturnsAsync(sheet);
        var page = Page();
        page.FindAll(".th-attendance-error").Should().ContainSingle();

        page.Find(".th-attendance-refresh").Click();

        page.WaitForAssertion(() => page.FindAll(".th-attendance-empty").Should().ContainSingle());
    }

    private AttendanceSheetHttpResponse Sheet(string? outcome = null) => SheetFor(_day, outcome);

    private AttendanceSheetHttpResponse SheetFor(TrainingOccurrenceHttpResponse occurrence, string? outcome) => new()
    {
        TrainingSessionId = _session.Id,
        TrainingOccurrenceId = occurrence.Id,
        StartsAt = occurrence.StartsAt,
        EndsAt = occurrence.EndsAt,
        CanRecord = (outcome is null or "Given") && occurrence.StartsAt <= DateTimeOffset.UtcNow,
        RecordingClosesAt = occurrence.EndsAt.AddDays(7),
        Entries = [_entry],
        Outcome = outcome is null ? null : new DayOutcomeHttpResponse
        {
            Kind = outcome,
            RecordedAt = occurrence.EndsAt,
            Cause = outcome == "NotGiven" ? "Other" : null
        }
    };

    private void Read(AttendanceSheetHttpResponse sheet) =>
        _attendance.Setup(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id)).ReturnsAsync(sheet);

    private IRenderedComponent<AttendanceSheetPage> Page(Guid? dayId = null) =>
        Render<AttendanceSheetPage>(parameters => parameters
            .Add(page => page.TrainingSessionId, _session.Id)
            .Add(page => page.TrainingOccurrenceId, dayId ?? _day.Id));

    /// <summary>A trainer explicitly declares teaching time once, including a deliberate zero.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(35)]
    public async Task InterruptedTeachingRequiresAnExplicitDeclaration(int minutes)
    {
        var before = Sheet("Interrupted");
        var after = Sheet("Interrupted");
        after.Outcome!.TaughtMinutes = minutes;
        _attendance.SetupSequence(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id))
            .ReturnsAsync(before).ReturnsAsync(after);
        var page = Page();
        page.Find(".th-teaching-save").HasAttribute("disabled").Should().BeTrue();
        await page.InvokeAsync(() => page.FindComponent<MudNumericField<int?>>().Instance.ValueChanged.InvokeAsync(minutes));
        page.Find(".th-teaching-save").Click();

        _attendance.Verify(client => client.DeclareTaughtMinutesAsync(_session.Id, _day.Id,
            It.Is<DeclareTaughtMinutesHttpRequest>(body => body.Minutes == minutes)), Times.Once);
        page.Find(".th-taught-minutes").TextContent.Should().Contain($"{minutes} min");
        page.FindAll(".th-teaching-save").Should().BeEmpty();
    }
}
