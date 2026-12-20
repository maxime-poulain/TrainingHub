using System.Reflection;
using System.Text.Json;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Authorization;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Sessions;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages.Sessions;

/// <summary>The trainer's private blocks and the occurrences that still need to move (ADR 0176).</summary>
public sealed class TrainerCalendarTests : ComponentTest
{
    private const string Version = "\"v1\"";
    private const string NextVersion = "\"v2\"";
    private readonly Mock<ITrainerCalendarClient> _calendar = new();
    private readonly UnavailabilityHttpResponse _period = new()
    {
        Id = Guid.CreateVersion7(),
        StartsAt = new DateTimeOffset(2030, 3, 30, 23, 0, 0, TimeSpan.Zero),
        EndsAt = new DateTimeOffset(2030, 3, 31, 22, 0, 0, TimeSpan.Zero)
    };

    /// <summary>Register the generated client with an empty calendar.</summary>
    public TrainerCalendarTests()
    {
        Services.AddSingleton(_calendar.Object);
        _calendar.Setup(client => client.GetTrainerCalendarAsync()).ReturnsAsync(Read());
    }

    /// <summary>The private route checks both the trainer claim and membership even for a direct visit.</summary>
    [Fact]
    public void TheCalendarRequiresAMemberWithATrainerClaim() =>
        typeof(TrainerCalendar).GetCustomAttributes<AuthorizeAttribute>().Select(attribute => attribute.Policy)
            .Should().Contain(SessionPolicies.Trainer).And.Contain(SessionPolicies.Member);

    /// <summary>An unfinished read cannot be mistaken for an empty calendar ready for a change.</summary>
    [Fact]
    public void Loading_OffersNoWritesUntilTheVersionArrives()
    {
        var pending = new TaskCompletionSource<SwaggerResponse<TrainerCalendarHttpResponse>>();
        _calendar.Setup(client => client.GetTrainerCalendarAsync()).Returns(pending.Task);

        var page = Render<TrainerCalendar>();

        page.FindAll(".th-calendar-loading").Should().ContainSingle();
        page.FindAll(".th-calendar-add, .th-calendar-empty").Should().BeEmpty();
        pending.SetResult(Read());
        page.WaitForAssertion(() => page.FindAll(".th-calendar-empty").Should().ContainSingle());
        page.Find(".th-calendar-add").HasAttribute("disabled").Should().BeFalse();
    }

    /// <summary>A failed read or missing version offers a retry without sending an unconditional write.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnUnusableRead_OffersARetry(bool unreachable)
    {
        _calendar.Setup(client => client.GetTrainerCalendarAsync()).Returns(() =>
            unreachable ? throw ApiExceptions.Unreachable() : Task.FromResult(Read(version: null)));
        var page = Render<TrainerCalendar>();

        page.FindAll(".th-calendar-error").Should().ContainSingle();
        page.FindAll(".th-calendar-add").Should().BeEmpty();

        _calendar.Setup(client => client.GetTrainerCalendarAsync()).ReturnsAsync(Read(_period));
        page.Find(".th-calendar-retry").Click();

        page.WaitForAssertion(() => page.FindAll(".th-calendar-period").Should().ContainSingle());
        page.FindAll(".th-calendar-error").Should().BeEmpty();
    }

    /// <summary>Even on an empty calendar a declaration carries the version and only the four Brussels values.</summary>
    [Fact]
    public async Task BlockingTime_SendsOnlyThePeriodAndRevealsEveryConflict()
    {
        var first = Conflict(7);
        var second = Conflict(12);
        _calendar.SetupSequence(client => client.GetTrainerCalendarAsync())
            .ReturnsAsync(Read())
            .ReturnsAsync(Read(_period, NextVersion, first, second));
        var page = Render<TrainerCalendar>();
        page.Find(".th-calendar-add").Click();

        page.FindAll("textarea, input[type=file]").Should().BeEmpty();
        page.Find(".th-calendar-save").HasAttribute("disabled").Should().BeTrue();
        await PressEnterAsync(page);
        _calendar.Verify(client => client.CreateUnavailabilityAsync(It.IsAny<string>(), It.IsAny<UnavailabilityHttpRequest>()), Times.Never);

        await SetDatesAsync(page);
        await PressEnterAsync(page);

        page.WaitForAssertion(() => page.FindAll(".th-calendar-open").Should().HaveCount(2));
        _calendar.Verify(client => client.CreateUnavailabilityAsync(Version, It.Is<UnavailabilityHttpRequest>(body =>
            body.StartDay == new DateTimeOffset(2030, 3, 31, 0, 0, 0, TimeSpan.Zero)
            && body.EndDay == new DateTimeOffset(2030, 4, 1, 0, 0, 0, TimeSpan.Zero)
            && body.StartsAt == TimeSpan.Zero && body.EndsAt == TimeSpan.Zero
            && OnlyPeriodFields(body))), Times.Once);
        page.FindAll(".th-calendar-open").Select(link => link.GetAttribute("href")).Should().Equal(
            $"/sessions/{first.TrainingSessionId}#occurrence-{first.TrainingOccurrenceId}",
            $"/sessions/{second.TrainingSessionId}#occurrence-{second.TrainingOccurrenceId}");
        page.Find(".th-calendar-conflicts").TextContent.Should().Contain("09:00 – 10:00").And.Contain("14:00 – 15:00");
        Shown().Should().Contain(message => message.Message == "Time blocked.");
    }

    /// <summary>The end of a block across the spring clock change uses the new Brussels offset.</summary>
    [Fact]
    public async Task EditingAcrossDaylightSavingTime_UsesBothLocalDatesAndTheVersionRead()
    {
        _calendar.SetupSequence(client => client.GetTrainerCalendarAsync())
            .ReturnsAsync(Read(_period, Version, Conflict(7)))
            .ReturnsAsync(Read(_period, NextVersion));
        var page = Render<TrainerCalendar>();
        page.Find(".th-calendar-edit").Click();

        var end = page.FindComponents<MudTimePicker>()[1];
        end.Instance.Time.Should().Be(TimeSpan.Zero);
        await page.InvokeAsync(() => end.Instance.TimeChanged.InvokeAsync(TimeSpan.FromHours(2)));
        page.Find(".th-calendar-save").Click();

        page.WaitForAssertion(() => page.FindAll(".th-calendar-conflicts").Should().BeEmpty());
        _calendar.Verify(client => client.ChangeUnavailabilityAsync(_period.Id, Version, It.Is<UnavailabilityHttpRequest>(body =>
            body.StartDay == new DateTimeOffset(2030, 3, 31, 0, 0, 0, TimeSpan.Zero)
            && body.EndDay == new DateTimeOffset(2030, 4, 1, 0, 0, 0, TimeSpan.Zero)
            && body.StartsAt == TimeSpan.Zero && body.EndsAt == TimeSpan.FromHours(2))));
        Shown().Should().Contain(message => message.Message == "Blocked time updated.");
    }

    /// <summary>Submitting twice cannot race the edit against itself, even from the keyboard.</summary>
    [Fact]
    public async Task WhileSaving_BlocksTheSecondSubmission()
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _calendar.Setup(client => client.GetTrainerCalendarAsync()).ReturnsAsync(Read(_period));
        _calendar.Setup(client => client.ChangeUnavailabilityAsync(_period.Id, Version, It.IsAny<UnavailabilityHttpRequest>()))
            .Returns(pending.Task);
        var page = Render<TrainerCalendar>();
        page.Find(".th-calendar-edit").Click();

        var submission = page.InvokeAsync(() => page.Find(".th-calendar-save").ClickAsync(new MouseEventArgs()));

        page.WaitForState(() => page.Find(".th-calendar-save").HasAttribute("disabled"));
        page.Find(".th-calendar-cancel").HasAttribute("disabled").Should().BeTrue();
        await PressEnterAsync(page);
        _calendar.Verify(client => client.ChangeUnavailabilityAsync(_period.Id, Version, It.IsAny<UnavailabilityHttpRequest>()), Times.Once);
        pending.SetResult();
        await submission;
        page.WaitForAssertion(() => page.FindAll(".th-calendar-period").Should().ContainSingle());
    }

    /// <summary>Cancellation leaves the calendar and its version untouched.</summary>
    [Fact]
    public void CancelingAnEdit_KeepsThePeriod()
    {
        _calendar.Setup(client => client.GetTrainerCalendarAsync()).ReturnsAsync(Read(_period));
        var page = Render<TrainerCalendar>();

        page.Find(".th-calendar-edit").Click();
        page.Find(".th-calendar-cancel").Click();

        page.FindAll(".th-calendar-period").Should().ContainSingle();
        _calendar.Verify(client => client.GetTrainerCalendarAsync(), Times.Once);
        _calendar.VerifyNoOtherCalls();
    }

    /// <summary>Only a confirmed removal releases the time and clears the list after a new read.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RemovingTime_AsksBeforeSendingTheVersion(bool confirm)
    {
        _calendar.SetupSequence(client => client.GetTrainerCalendarAsync())
            .ReturnsAsync(Read(_period, Version, Conflict(7)))
            .ReturnsAsync(Read(version: NextVersion));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<TrainerCalendar>();
        await page.InvokeAsync(() => page.Find(".th-calendar-remove").Click());

        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Remove this block?"));
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == (confirm ? "Remove" : "Cancel")).Click();

        if (confirm)
        {
            page.WaitForAssertion(() => page.FindAll(".th-calendar-empty").Should().ContainSingle());
            page.FindAll(".th-calendar-conflicts").Should().BeEmpty();
            _calendar.Verify(client => client.RemoveUnavailabilityAsync(_period.Id, Version), Times.Once);
        }
        else
        {
            page.FindAll(".th-calendar-period").Should().ContainSingle();
            _calendar.Verify(client => client.RemoveUnavailabilityAsync(_period.Id, Version), Times.Never);
        }
    }

    /// <summary>A race reloads the winning state and never replays the change automatically.</summary>
    [Theory]
    [InlineData(409)]
    [InlineData(412)]
    [InlineData(404)]
    public void AStaleEdit_ShowsTheLatestConflictsBeforeAnotherAttempt(int statusCode)
    {
        _calendar.SetupSequence(client => client.GetTrainerCalendarAsync())
            .ReturnsAsync(Read(_period))
            .ReturnsAsync(Read(_period, NextVersion, Conflict(12)))
            .ReturnsAsync(Read(_period));
        _calendar.Setup(client => client.ChangeUnavailabilityAsync(_period.Id, Version, It.IsAny<UnavailabilityHttpRequest>()))
            .ThrowsAsync(ApiExceptions.Refused(statusCode, "The calendar changed."));
        var page = Render<TrainerCalendar>();
        page.Find(".th-calendar-edit").Click();
        page.Find(".th-calendar-save").Click();

        page.WaitForAssertion(() => page.Find(".th-calendar-stale").TextContent.Should().Contain("Your calendar changed."));
        page.FindAll(".th-calendar-open").Should().ContainSingle();
        _calendar.Verify(client => client.ChangeUnavailabilityAsync(_period.Id, It.IsAny<string>(), It.IsAny<UnavailabilityHttpRequest>()), Times.Once);
        page.Find(".th-calendar-edit").Click();
        page.Find(".th-calendar-save").Click();

        _calendar.Verify(client => client.ChangeUnavailabilityAsync(_period.Id, NextVersion, It.IsAny<UnavailabilityHttpRequest>()), Times.Once);
    }

    /// <summary>Refusals remain beside the editable values and never report success.</summary>
    [Theory]
    [InlineData(400, "Unavailability must end after it starts and in the future.")]
    [InlineData(403, "You are no longer allowed")]
    [InlineData(503, "Check your calendar")]
    public void ARefusedEdit_PreservesTheInputAndExplainsTheFailure(int status, string message)
    {
        _calendar.Setup(client => client.GetTrainerCalendarAsync()).ReturnsAsync(Read(_period));
        _calendar.Setup(client => client.ChangeUnavailabilityAsync(_period.Id, Version, It.IsAny<UnavailabilityHttpRequest>()))
            .ThrowsAsync(status == 400 ? ApiExceptions.RefusedWithDomainErrors(status, message) : ApiExceptions.Bare(status));
        var page = Render<TrainerCalendar>();
        page.Find(".th-calendar-edit").Click();
        page.Find(".th-calendar-save").Click();

        page.WaitForAssertion(() => page.Find(".th-calendar-error").TextContent.Should().Contain(message));
        page.FindAll(".th-calendar-save").Should().ContainSingle();
        Shown().Should().BeEmpty();
        _calendar.Verify(client => client.GetTrainerCalendarAsync(), Times.Once);
    }

    /// <summary>A suspended trainer keeps access to their own calendar with all writes disabled.</summary>
    [Fact]
    public void ASuspendedTrainer_SeesTheBlocksWithoutChangingThem()
    {
        Standing.Setup(source => source.GetAsync()).ReturnsAsync(new TrainerStanding(true, "Suspended"));
        _calendar.Setup(client => client.GetTrainerCalendarAsync()).ReturnsAsync(Read(_period, Version, Conflict(7)));

        var page = Render<TrainerCalendar>();

        page.FindAll(".th-calendar-open").Should().ContainSingle();
        page.FindAll(".th-calendar-add, .th-calendar-edit, .th-calendar-remove").Should().HaveCount(3)
            .And.OnlyContain(button => button.HasAttribute("disabled"));
    }

    private static bool OnlyPeriodFields(UnavailabilityHttpRequest request) =>
        JsonSerializer.SerializeToElement(request).EnumerateObject().Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal).SetEquals(["startDay", "startsAt", "endDay", "endsAt"]);

    private static async Task SetDatesAsync(IRenderedComponent<TrainerCalendar> page)
    {
        var dates = page.FindComponents<MudDatePicker>();
        var times = page.FindComponents<MudTimePicker>();
        await page.InvokeAsync(() => dates[0].Instance.DateChanged.InvokeAsync(new DateTime(2030, 3, 31)));
        await page.InvokeAsync(() => times[0].Instance.TimeChanged.InvokeAsync(TimeSpan.Zero));
        await page.InvokeAsync(() => dates[1].Instance.DateChanged.InvokeAsync(new DateTime(2030, 4, 1)));
        await page.InvokeAsync(() => times[1].Instance.TimeChanged.InvokeAsync(TimeSpan.Zero));
    }

    private static CalendarConflictHttpResponse Conflict(int utcHour) => new()
    {
        TrainingSessionId = Guid.CreateVersion7(),
        TrainingOccurrenceId = Guid.CreateVersion7(),
        StartsAt = new DateTimeOffset(2030, 3, 31, utcHour, 0, 0, TimeSpan.Zero),
        EndsAt = new DateTimeOffset(2030, 3, 31, utcHour + 1, 0, 0, TimeSpan.Zero)
    };

    private static SwaggerResponse<TrainerCalendarHttpResponse> Read(
        UnavailabilityHttpResponse? period = null,
        string? version = Version,
        params CalendarConflictHttpResponse[] conflicts)
    {
        var headers = new Dictionary<string, IEnumerable<string>>();
        if (version is not null)
        {
            headers["ETag"] = [version];
        }

        return new SwaggerResponse<TrainerCalendarHttpResponse>(200, headers, new TrainerCalendarHttpResponse
        {
            Unavailabilities = period is null ? [] : [period],
            OccurrencesToReschedule = [.. conflicts]
        });
    }
}
