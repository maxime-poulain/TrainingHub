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

        page.Find(".th-attendance-outcome").TextContent.Should().Contain("Day interrupted");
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

        page.WaitForAssertion(() => page.Find(".th-attendance-outcome").TextContent.Should().Contain("Day given"));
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

        page.WaitForAssertion(() => page.Find(".th-attendance-outcome").TextContent.Should().Contain("Day not given"));
        _attendance.Verify(client => client.DeclareDayNotGivenAsync(_session.Id, _day.Id,
            It.Is<DeclareDayNotGivenHttpRequest>(body => body.Cause == cause && body.Note == expected)), Times.Once);
        if (expected is not null)
        {
            page.Find(".th-attendance-note").TextContent.Should().Contain(expected);
        }
    }

    /// <summary>Once recorded, a result can only be read. Marks follow their own policy.</summary>
    [Theory]
    [InlineData("Given", "Day given")]
    [InlineData("NotGiven", "Day not given")]
    [InlineData("Interrupted", "Day interrupted")]
    [InlineData("PresumedGiven", "Day presumed given")]
    public void AnOutcomeIsNeverOfferedForChange(string kind, string wording)
    {
        Read(Sheet(kind));
        var page = Page();

        page.Find(".th-attendance-outcome").TextContent.Should().Contain(wording);
        page.FindAll(".th-attendance-settlement").Should().BeEmpty();
        page.FindAll(".th-mark-Late").Should().ContainSingle();
    }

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
        var sheet = Sheet("Given");
        sheet.TrainingOccurrenceId = next.Id;
        sheet.StartsAt = next.StartsAt;
        sheet.EndsAt = next.EndsAt;
        sheet.Entries = [];
        _attendance.Setup(client => client.GetAttendanceSheetAsync(_session.Id, next.Id)).ReturnsAsync(sheet);
        var page = Page();
        page.FindAll(".th-attendance-busy").Should().ContainSingle();

        page.Render(parameters => parameters
            .Add(view => view.TrainingSessionId, _session.Id)
            .Add(view => view.TrainingOccurrenceId, next.Id));
        page.WaitForAssertion(() => page.FindAll(".th-attendance-empty").Should().ContainSingle());
        await page.InvokeAsync(() => pending.SetResult(Sheet("Interrupted")));

        page.Find(".th-attendance-outcome").TextContent.Should().Contain("Day given");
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
        page.Find(".th-attendance-outcome").TextContent.Should().Contain("Day presumed given");
        page.FindAll(".th-attendance-close").Should().BeEmpty();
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

    private AttendanceSheetHttpResponse Sheet(string? outcome = null) => new()
    {
        TrainingSessionId = _session.Id,
        TrainingOccurrenceId = _day.Id,
        StartsAt = _day.StartsAt,
        EndsAt = _day.EndsAt,
        Entries = [_entry],
        Outcome = outcome is null ? null : new DayOutcomeHttpResponse
        {
            Kind = outcome,
            RecordedAt = _day.EndsAt,
            Cause = outcome == "NotGiven" ? "Other" : null
        }
    };

    private void Read(AttendanceSheetHttpResponse sheet) =>
        _attendance.Setup(client => client.GetAttendanceSheetAsync(_session.Id, _day.Id)).ReturnsAsync(sheet);

    private IRenderedComponent<AttendanceSheetPage> Page(Guid? dayId = null) =>
        Render<AttendanceSheetPage>(parameters => parameters
            .Add(page => page.TrainingSessionId, _session.Id)
            .Add(page => page.TrainingOccurrenceId, dayId ?? _day.Id));
}
