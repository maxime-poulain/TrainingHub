using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>The trainer's attendance actions, using the sheet for the exact occurrence.</summary>
public sealed class OccurrenceAttendanceTests : ComponentTest
{
    private readonly Mock<IAttendanceClient> _attendance = new();
    private readonly Guid _session = Guid.CreateVersion7();
    private readonly Guid _participant = Guid.CreateVersion7();

    /// <summary>Registers the attendance API stand-in.</summary>
    public OccurrenceAttendanceTests() => Services.AddSingleton(_attendance.Object);

    /// <summary>A future occurrence does not ask the API for a sheet or offer a button.</summary>
    [Fact]
    public void BeforeTheStart_ThereIsNoSheetToOpen()
    {
        var occurrence = Occurrence(DateTimeOffset.UtcNow.AddHours(1), DateTimeOffset.UtcNow.AddHours(2));
        var view = View(occurrence);

        view.FindAll(".th-attendance-open").Should().BeEmpty();
        _attendance.VerifyNoOtherCalls();
    }

    /// <summary>A trainer opens a sheet, reads the roster and takes a mark while the day is under way.</summary>
    [Fact]
    public void WhileUnderWay_TheTrainerReadsAndMarksButCannotSettle()
    {
        var occurrence = UnderWay();
        _attendance.SetupSequence(api => api.GetAttendanceSheetAsync(_session, occurrence.Id))
            .ReturnsAsync(Sheet(occurrence))
            .ReturnsAsync(Sheet(occurrence, "Late"));
        var view = View(occurrence);

        view.Find(".th-attendance-open").Click();
        view.WaitForAssertion(() => view.Find(".th-attendance-name").TextContent.Should().Be("Ada Lovelace"));
        view.Find(".th-attendance-current-mark").TextContent.Should().Be("Not recorded");
        view.FindAll(".th-attendance-close").Should().BeEmpty();
        view.Find(".th-attendance-set-mark[data-mark='Late']").Click();
        view.WaitForAssertion(() => view.Find(".th-attendance-current-mark").TextContent.Should().Be("Late"));

        _attendance.Verify(api => api.OpenAttendanceSheetAsync(_session, occurrence.Id), Times.Once);
        _attendance.Verify(api => api.RecordAttendanceMarkAsync(_session, occurrence.Id, _participant,
            It.Is<RecordAttendanceMarkHttpRequest>(request => request.Mark == "Late")), Times.Once);
    }

    /// <summary>Closing is confirmed by the trainer, then the outcome is read back.</summary>
    [Fact]
    public void AfterTheEnd_ClosingAsksAndThenShowsTheFinalOutcome()
    {
        var occurrence = Ended();
        _attendance.SetupSequence(api => api.GetAttendanceSheetAsync(_session, occurrence.Id))
            .ReturnsAsync(Sheet(occurrence)).ReturnsAsync(Sheet(occurrence, outcome: "Given"));
        var view = View(occurrence);
        view.Find(".th-attendance-open").Click();

        view.WaitForAssertion(() => view.Find(".th-attendance-close").Click());
        _attendance.Verify(api => api.CloseAttendanceSheetAsync(_session, occurrence.Id), Times.Never);
        view.Find(".th-attendance-keep-open").Click();
        view.Find(".th-attendance-close").Click();
        view.Find(".th-attendance-confirm").Click();
        view.WaitForAssertion(() => view.Find(".th-attendance-outcome").TextContent.Should().Contain("was given"));
        view.FindAll(".th-attendance-close").Should().BeEmpty();
        _attendance.Verify(api => api.CloseAttendanceSheetAsync(_session, occurrence.Id), Times.Once);
    }

    /// <summary>A declaration needs one of the three allowed causes, and only sends a private note to the API.</summary>
    [Theory]
    [InlineData("  The venue was closed.  ", "The venue was closed.")]
    [InlineData("  ", null)]
    public async Task NotGiven_UsesTheChosenCauseAndOptionalNote(string typed, string? expected)
    {
        Render<MudPopoverProvider>();
        var occurrence = Ended();
        _attendance.SetupSequence(api => api.GetAttendanceSheetAsync(_session, occurrence.Id))
            .ReturnsAsync(Sheet(occurrence)).ReturnsAsync(Sheet(occurrence, outcome: "NotGiven", note: expected));
        var view = View(occurrence);
        view.Find(".th-attendance-open").Click();
        view.WaitForAssertion(() => view.Find(".th-attendance-not-given").Click());

        view.Find(".th-attendance-confirm").HasAttribute("disabled").Should().BeTrue();
        view.FindComponents<MudSelectItem<string>>().Select(item => item.Instance.Value)
            .Should().Equal("TrainerUnavailable", "VenueUnavailable", "Other");
        await view.InvokeAsync(() => view.FindComponent<MudSelect<string>>().Instance.ValueChanged.InvokeAsync("VenueUnavailable"));
        await view.InvokeAsync(() => view.FindComponent<MudTextField<string>>().Instance.ValueChanged.InvokeAsync(typed));
        view.Find(".th-attendance-confirm").Click();
        view.WaitForAssertion(() => view.Find(".th-attendance-outcome").TextContent.Should().Contain("was not given"));

        _attendance.Verify(api => api.DeclareDayNotGivenAsync(_session, occurrence.Id,
            It.Is<DeclareDayNotGivenHttpRequest>(request => request.Cause == "VenueUnavailable" && request.Note == expected)),
            Times.Once);
    }

    /// <summary>A final outcome cannot be changed; the current rule still permits correcting a participant's mark.</summary>
    [Theory]
    [InlineData("Given", "The occurrence was given.")]
    [InlineData("NotGiven", "The occurrence was not given.")]
    [InlineData("PresumedGiven", "The occurrence was presumed given.")]
    [InlineData("Interrupted", "The occurrence was interrupted.")]
    [InlineData("Unknown", "The occurrence has a recorded outcome.")]
    public void RecordedOutcomes_AreDisplayedAndNeverOfferedForChange(string outcome, string wording)
    {
        var occurrence = Ended();
        _attendance.Setup(api => api.GetAttendanceSheetAsync(_session, occurrence.Id))
            .ReturnsAsync(Sheet(occurrence, "Absent", outcome));
        var view = View(occurrence);
        view.Find(".th-attendance-open").Click();

        view.WaitForAssertion(() => view.Find(".th-attendance-outcome").TextContent.Should().Contain(wording));
        view.FindAll(".th-attendance-close, .th-attendance-not-given").Should().BeEmpty();
        view.Find(".th-attendance-set-mark[data-mark='Late']").HasAttribute("disabled").Should().BeFalse();
    }

    /// <summary>A suspended trainer only reads and cannot open, mark, or settle.</summary>
    [Fact]
    public void Suspended_OnlyReadsTheExistingSheet()
    {
        var occurrence = Ended();
        _attendance.Setup(api => api.GetAttendanceSheetAsync(_session, occurrence.Id)).ReturnsAsync(Sheet(occurrence));
        var view = View(occurrence, readOnly: true);
        view.Find(".th-attendance-open").Click();

        view.WaitForAssertion(() => view.Find(".th-attendance-read-only").TextContent.Should().Contain("cannot change"));
        view.FindAll(".th-attendance-set-mark, .th-attendance-close, .th-attendance-not-given").Should().BeEmpty();
        _attendance.Verify(api => api.OpenAttendanceSheetAsync(_session, occurrence.Id), Times.Never);
    }

    /// <summary>A missing sheet and a rejected write are distinct, localized states.</summary>
    [Fact]
    public void MissingSheetAndRefusedWrite_AreShownWithoutInventingMarks()
    {
        var occurrence = Ended();
        _attendance.Setup(api => api.GetAttendanceSheetAsync(_session, occurrence.Id))
            .ThrowsAsync(new ApiException("not found", 404, null, new Dictionary<string, IEnumerable<string>>(), null));
        var suspended = View(occurrence, readOnly: true);
        suspended.Find(".th-attendance-open").Click();
        suspended.WaitForAssertion(() => suspended.FindAll(".th-attendance-missing").Should().ContainSingle());

        _attendance.Setup(api => api.OpenAttendanceSheetAsync(_session, occurrence.Id))
            .ThrowsAsync(new ApiException<ProblemDetails>("refused", 409, null,
                new Dictionary<string, IEnumerable<string>>(), new ProblemDetails { Detail = "The sheet changed." }, null));
        var active = View(occurrence);
        active.Find(".th-attendance-open").Click();
        active.WaitForAssertion(() => active.Find(".th-attendance-error").TextContent.Should().Contain("The sheet changed."));
        active.FindAll(".th-attendance-current-mark").Should().BeEmpty();
    }

    /// <summary>A future replacement of an already started day can be read, but its marks cannot be written early.</summary>
    [Fact]
    public void MovedDay_ReadsTheExistingSheetBeforeItsReplacementStarts()
    {
        var now = DateTimeOffset.UtcNow;
        var occurrence = Occurrence(now.AddDays(1), now.AddDays(1).AddHours(2));
        occurrence.Reschedules.Add(new OccurrenceRescheduleHttpResponse
        {
            PreviousStartsAt = now.AddHours(-2),
            RescheduledAt = now.AddHours(-1)
        });
        _attendance.Setup(api => api.GetAttendanceSheetAsync(_session, occurrence.Id)).ReturnsAsync(Sheet(occurrence, "Present"));
        var view = View(occurrence);
        view.Find(".th-attendance-open").Click();

        view.WaitForAssertion(() => view.Find(".th-attendance-current-mark").TextContent.Should().Be("Present"));
        view.FindAll(".th-attendance-set-mark, .th-attendance-close").Should().BeEmpty();
        _attendance.Verify(api => api.OpenAttendanceSheetAsync(_session, occurrence.Id), Times.Never);
    }

    /// <summary>A late response for the morning never replaces the afternoon sheet or redirects its write.</summary>
    [Fact]
    public async Task SameDay_TheTwoTicketsKeepTheirOwnResponseAndTarget()
    {
        var today = DateTimeOffset.UtcNow.AddDays(-1).Date;
        var morning = Occurrence(new DateTimeOffset(today.AddHours(9), TimeSpan.Zero), new DateTimeOffset(today.AddHours(11), TimeSpan.Zero));
        var afternoon = Occurrence(new DateTimeOffset(today.AddHours(14), TimeSpan.Zero), new DateTimeOffset(today.AddHours(16), TimeSpan.Zero));
        var delayed = new TaskCompletionSource<AttendanceSheetHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _attendance.Setup(api => api.GetAttendanceSheetAsync(_session, morning.Id)).Returns(delayed.Task);
        _attendance.Setup(api => api.GetAttendanceSheetAsync(_session, afternoon.Id)).ReturnsAsync(Sheet(afternoon, "Absent"));
        Services.AddSingleton(Mock.Of<ITrainingSessionClient>());
        var session = TrainingSessionSamples.Draft(_session);
        session.Id = _session;
        session.Status = "Published";
        session.Occurrences = [morning, afternoon];
        var planning = Render<SessionPlanning>(parameters => parameters.Add(view => view.Session, session));
        var opened = planning.FindAll(".th-attendance-open");
        var first = opened[0].ClickAsync(new MouseEventArgs());
        await opened[1].ClickAsync(new MouseEventArgs());

        planning.WaitForAssertion(() => planning.FindAll(".th-attendance-current-mark").Should().ContainSingle());
        delayed.SetResult(Sheet(morning, "Present"));
        await first;
        planning.WaitForAssertion(() => planning.FindAll(".th-attendance-current-mark").Select(cell => cell.TextContent)
            .Should().Equal("Present", "Absent"));
        planning.FindAll(".th-attendance")[1].QuerySelector(".th-attendance-set-mark[data-mark='Late']")!.Click();
        _attendance.Verify(api => api.RecordAttendanceMarkAsync(_session, afternoon.Id, _participant,
            It.Is<RecordAttendanceMarkHttpRequest>(request => request.Mark == "Late")), Times.Once);
    }

    /// <summary>An occurrence that had not started when the session was canceled cannot open a sheet.</summary>
    [Fact]
    public void CanceledBeforeTheStart_ThereIsNoSheet()
    {
        var occurrence = Ended();
        var view = View(occurrence, canceledAt: occurrence.StartsAt.AddMinutes(-1));
        view.FindAll(".th-attendance-open").Should().BeEmpty();
        _attendance.VerifyNoOtherCalls();
    }

    /// <summary>A reschedule refreshes the open sheet and an old request cannot replace it.</summary>
    [Fact]
    public async Task Reschedule_TheNewScheduleWinsOverAnOutstandingRead()
    {
        var original = UnderWay();
        var replacement = Occurrence(original.StartsAt.AddDays(1), original.EndsAt.AddDays(1));
        replacement.Id = original.Id;
        replacement.Reschedules.Add(new OccurrenceRescheduleHttpResponse
        {
            PreviousStartsAt = original.StartsAt,
            RescheduledAt = DateTimeOffset.UtcNow
        });
        var delayed = new TaskCompletionSource<AttendanceSheetHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _attendance.SetupSequence(api => api.GetAttendanceSheetAsync(_session, original.Id))
            .Returns(delayed.Task)
            .ReturnsAsync(Sheet(replacement, "Late"));
        var view = View(original);
        var first = view.Find(".th-attendance-open").ClickAsync(new MouseEventArgs());
        view.Render(parameters => parameters.Add(component => component.Occurrence, replacement));
        view.WaitForAssertion(() => view.Find(".th-attendance-current-mark").TextContent.Should().Be("Late"));

        delayed.SetResult(Sheet(original, "Absent"));
        await first;

        view.Find(".th-attendance-current-mark").TextContent.Should().Be("Late");
        view.FindAll(".th-attendance-set-mark").Should().BeEmpty();
    }

    /// <summary>Handles an empty roster and a transient failure without creating a new sheet on a read.</summary>
    [Fact]
    public void ReadOnly_AnEmptyRosterCanBeRefreshedAfterAnOutage()
    {
        var occurrence = Ended();
        var empty = Sheet(occurrence);
        empty.Entries.Clear();
        _attendance.SetupSequence(api => api.GetAttendanceSheetAsync(_session, occurrence.Id))
            .ThrowsAsync(ApiExceptions.Unreachable())
            .ReturnsAsync(empty);
        var view = View(occurrence, readOnly: true);
        view.Find(".th-attendance-open").Click();
        view.WaitForAssertion(() => view.Find(".th-attendance-error").TextContent.Should().Contain("could not"));

        view.Find(".th-attendance-open").Click();

        view.WaitForAssertion(() => view.FindAll(".th-attendance-empty").Should().ContainSingle());
        _attendance.Verify(api => api.OpenAttendanceSheetAsync(_session, occurrence.Id), Times.Never);
    }

    private IRenderedComponent<OccurrenceAttendance> View(
        TrainingOccurrenceHttpResponse occurrence, bool readOnly = false, DateTimeOffset? canceledAt = null) =>
        Render<OccurrenceAttendance>(parameters => parameters
            .Add(view => view.SessionId, _session)
            .Add(view => view.Occurrence, occurrence)
            .Add(view => view.ReadOnly, readOnly)
            .Add(view => view.CanceledAt, canceledAt));

    private AttendanceSheetHttpResponse Sheet(
        TrainingOccurrenceHttpResponse occurrence, string mark = "NotRecorded", string? outcome = null, string? note = null) => new()
        {
            TrainingSessionId = _session,
            TrainingOccurrenceId = occurrence.Id,
            StartsAt = occurrence.StartsAt,
            EndsAt = occurrence.EndsAt,
            Outcome = outcome is null ? null : new DayOutcomeHttpResponse
            {
                Kind = outcome,
                Cause = outcome == "NotGiven" ? "VenueUnavailable" : null,
                Note = note,
                RecordedAt = occurrence.EndsAt
            },
            Entries = [new AttendanceEntryHttpResponse
            {
                EnrollmentId = _participant, Firstname = "Ada", Lastname = "Lovelace", Seat = "Remote", Mark = mark
            }]
        };

    private static TrainingOccurrenceHttpResponse UnderWay()
    {
        var now = DateTimeOffset.UtcNow;
        return Occurrence(now.AddHours(-1), now.AddHours(1));
    }

    private static TrainingOccurrenceHttpResponse Ended()
    {
        var now = DateTimeOffset.UtcNow;
        return Occurrence(now.AddHours(-2), now.AddHours(-1));
    }

    private static TrainingOccurrenceHttpResponse Occurrence(DateTimeOffset starts, DateTimeOffset ends) => new()
    {
        Id = Guid.CreateVersion7(),
        StartsAt = starts,
        EndsAt = ends
    };
}
