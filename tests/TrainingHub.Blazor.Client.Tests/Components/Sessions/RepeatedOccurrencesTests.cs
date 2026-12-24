using System.Net;
using System.Text.Json;
using System.Web;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>Planning reads the calendar, then submits all the reviewed Brussels dates in one action.</summary>
public sealed class RepeatedOccurrencesTests : ComponentTest
{
    private static readonly DateTimeOffset Thursday = new(2027, 3, 25, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Evening = TimeSpan.FromHours(21);
    private readonly TrainingSessionHttpResponse _session = TrainingSessionSamples.Draft(Guid.CreateVersion7());
    private readonly Mock<ITrainingSessionClient> _sessions = new();
    private int _reloads;

    /// <summary>Registers the generated clients.</summary>
    public RepeatedOccurrencesTests()
    {
        Services.AddSingleton(_sessions.Object);
        Services.AddSingleton(Mock.Of<IAttendanceClient>());
    }

    /// <summary>Enter previews the total count across a clock change. Canceling reserves nothing.</summary>
    [Fact]
    public async Task WeeklyPreviewKeepsBothWallTimesAndCancelSendsNoWrite()
    {
        _sessions.Setup(client => client.GetOccurrencePreviewAsync(
            _session.Id, Thursday, Evening, TimeSpan.Zero, 3, "Weekly")).ReturnsAsync(Preview(0, 7, 14));
        var planning = Open();
        planning.Find(".th-repeat-preview").HasAttribute("disabled").Should().BeTrue();
        await EnterAsync(planning, 3);
        planning.Find(".th-repeat-weekly input").Click();

        await PressEnterAsync(planning);

        planning.FindAll(".th-repeat-date .th-day-number").Select(day => day.TextContent)
            .Should().Equal("25", "1", "8");
        planning.FindAll(".th-repeat-date .th-day-hours").Should()
            .OnlyContain(hours => hours.TextContent.Contains("21:00 – 00:00"));
        planning.Find(".th-repeat-edit").GetAttribute("aria-label").Should().Contain("2027").And.Contain("21:00");
        await PressAsync(planning, ".th-repeat-cancel");

        planning.FindAll(".th-repeat").Should().BeEmpty();
        VerifyNoWrite();
    }

    /// <summary>Consecutive dates follow the server calendar. Saturday may end at midnight.</summary>
    [Fact]
    public async Task APreviewSkippingSundayAndEasterMondaySavesOneExplicitSelection()
    {
        _sessions.Setup(client => client.GetOccurrencePreviewAsync(
            _session.Id, Thursday, Evening, TimeSpan.Zero, 4, "Consecutive")).ReturnsAsync(Preview(0, 1, 2, 5));
        AddTrainingOccurrencesHttpRequest? submitted = null;
        _sessions.Setup(client => client.AddTrainingOccurrencesAsync(_session.Id, It.IsAny<AddTrainingOccurrencesHttpRequest>()))
            .Callback<Guid, AddTrainingOccurrencesHttpRequest>((_, request) => submitted = request)
            .Returns(Task.CompletedTask);
        var planning = Open();
        await EnterAsync(planning, 4);
        await PressAsync(planning, ".th-repeat-preview");

        planning.FindAll(".th-repeat-date .th-day-number").Select(day => day.TextContent)
            .Should().Equal("25", "26", "27", "30");
        VerifyNoWrite();
        await PressAsync(planning, ".th-repeat-save");

        planning.WaitForAssertion(() => _reloads.Should().Be(1));
        submitted!.Occurrences.Select(row => row.Day).Should().Equal(
            Thursday, Thursday.AddDays(1), Thursday.AddDays(2), Thursday.AddDays(5));
        submitted.Occurrences.Should().OnlyContain(row => row.StartsAt == Evening && row.EndsAt == TimeSpan.Zero);
        _sessions.Verify(client => client.AddTrainingOccurrencesAsync(_session.Id, It.IsAny<AddTrainingOccurrencesHttpRequest>()), Times.Once);
        _sessions.Verify(client => client.PlanTrainingOccurrenceAsync(It.IsAny<Guid>(), It.IsAny<PlanTrainingOccurrenceHttpRequest>()), Times.Never);
        Shown().Should().Contain(snackbar => snackbar.Message == "Schedule saved.");
    }

    /// <summary>A room taken after the preview leaves the complete selection open for correction.</summary>
    [Fact]
    public async Task ABookedRoomAfterPreview_LeavesEveryDateEditable()
    {
        _session.Status = "Published";
        _session.Delivery = TrainingSessionSamples.Published(_session.TrainingId).Delivery;
        _session.Delivery!.Place!.RoomCode = "BXL-A";
        _sessions.Setup(client => client.GetOccurrencePreviewAsync(
            _session.Id, Thursday, Evening, TimeSpan.Zero, 2, "Consecutive")).ReturnsAsync(Preview(0, 1));
        _sessions.Setup(client => client.AddTrainingOccurrencesAsync(_session.Id, It.IsAny<AddTrainingOccurrencesHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, ApiExceptions.RoomUnavailable));
        var planning = Open();
        await EnterAsync(planning, 2);
        await PressAsync(planning, ".th-repeat-preview");

        await PressAsync(planning, ".th-repeat-save");

        planning.WaitForAssertion(() => planning.Find(".th-repeat-error").TextContent.Should().Contain(ApiExceptions.RoomUnavailable));
        planning.FindAll(".th-repeat-edit").Should().HaveCount(2).And.OnlyContain(button => !button.HasAttribute("disabled"));
        _reloads.Should().Be(0);
    }

    /// <summary>The generated client sends calendar dates and local times through both query parameters and JSON.</summary>
    [Fact]
    public async Task ThePreviewAndConfirmationCarryTheSameBrusselsHoursOnTheWire()
    {
        Task<string>? body = null;
        var factory = new StubHttpClientFactory(request =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""
                        {"occurrences":[{"day":"2027-03-25","occupied":false},{"day":"2027-04-01","occupied":false}]}
                        """)
                };
            }

            body = request.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        using var http = factory.CreateClient(HttpClientNames.Api);
        Services.AddSingleton<ITrainingSessionClient>(new TrainingSessionClient(http));
        var planning = Open();
        await EnterAsync(planning, 2);
        // A date picker can return a local DateTime on a device outside Brussels.
        var localDay = DateTime.SpecifyKind(Thursday.Date, DateTimeKind.Local);
        await planning.InvokeAsync(() => planning.FindComponent<DayAndHoursFields>().Instance.DayChanged.InvokeAsync(localDay));
        planning.Find(".th-repeat-weekly input").Click();
        await PressAsync(planning, ".th-repeat-preview");

        planning.WaitForAssertion(() => planning.FindAll(".th-repeat-date").Should().HaveCount(2));
        var query = HttpUtility.ParseQueryString(factory.Requests.Single().RequestUri!.Query);
        query["day"].Should().Be("2027-03-25");
        query["startsAt"].Should().Be("21:00:00");
        query["endsAt"].Should().Be("00:00:00");
        query["count"].Should().Be("2");
        query["pattern"].Should().Be("Weekly");

        await PressAsync(planning, ".th-repeat-save");

        planning.WaitForAssertion(() => _reloads.Should().Be(1));
        factory.Requests.Select(request => request.Method).Should().Equal(HttpMethod.Get, HttpMethod.Post);
        using var payload = JsonDocument.Parse(await body!);
        var dates = payload.RootElement.GetProperty("occurrences").EnumerateArray().ToArray();
        dates.Select(date => date.GetProperty("day").GetString()).Should().Equal("2027-03-25", "2027-04-01");
        dates.Should().OnlyContain(date => date.GetProperty("startsAt").GetString() == "21:00:00"
            && date.GetProperty("endsAt").GetString() == "00:00:00");
    }

    /// <summary>A calendar warning stays beside its date. Editing one ticket preserves the other selections.</summary>
    [Fact]
    public async Task AnOccupiedDateCanBeCorrectedBeforeSaving()
    {
        var preview = Preview(0, 1);
        preview.Occurrences[^1].Occupied = true;
        _sessions.Setup(client => client.GetOccurrencePreviewAsync(
            _session.Id, Thursday, Evening, TimeSpan.Zero, 2, "Consecutive")).ReturnsAsync(preview);
        var dialogs = Render<MudDialogProvider>();
        var planning = Open();
        await EnterAsync(planning, 2);
        await PressAsync(planning, ".th-repeat-preview");

        planning.FindAll(".th-repeat-date")[1].TextContent.Should().Contain("already booked");
        await planning.InvokeAsync(() => planning.FindAll(".th-repeat-edit")[1].Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-occurrence-confirm").Should().ContainSingle());
        var fields = dialogs.FindComponent<DayAndHoursFields>();
        fields.Instance.Day.Should().Be(Thursday.AddDays(1).Date);
        await dialogs.InvokeAsync(() => fields.Instance.DayChanged.InvokeAsync(Thursday.AddDays(2).Date));
        await dialogs.InvokeAsync(() => fields.Instance.StartsAtChanged.InvokeAsync(TimeSpan.FromHours(20)));
        dialogs.Find(".th-occurrence-confirm").Click();

        planning.WaitForAssertion(() => planning.FindAll(".th-repeat-conflict").Should().BeEmpty());
        planning.FindAll(".th-repeat-date .th-day-number").Select(day => day.TextContent).Should().Equal("25", "27");
        VerifyNoWrite();
        await PressAsync(planning, ".th-repeat-save");
        _sessions.Verify(client => client.AddTrainingOccurrencesAsync(_session.Id,
            It.Is<AddTrainingOccurrencesHttpRequest>(request =>
                request.Occurrences[0].Day == Thursday && request.Occurrences[0].StartsAt == Evening
                && request.Occurrences[1].Day == Thursday.AddDays(2)
                && request.Occurrences[1].StartsAt == TimeSpan.FromHours(20))));
    }

    /// <summary>A newly occupied final date rejects the batch. Keep every ticket and display each refusal in context.</summary>
    [Fact]
    public async Task ARefusalAfterPreviewKeepsEveryChoiceAndPointsToEachConflict()
    {
        _sessions.Setup(client => client.GetOccurrencePreviewAsync(
            _session.Id, Thursday, Evening, TimeSpan.Zero, 3, "Consecutive")).ReturnsAsync(Preview(0, 1, 2));
        var refusal = ApiExceptions.Refused(409, "Calendar changed.");
        refusal.Result.AdditionalProperties["domainErrors"] = JsonSerializer.SerializeToElement(new[]
        {
            new { itemIndex = (int?)2, errorCode = "TrainerCalendar.Overlap", errorMessage = "This time is already taken." },
            new { itemIndex = (int?)0, errorCode = "TrainingSession.OccurrencesOverlap", errorMessage = "Another occurrence overlaps." },
            new { itemIndex = (int?)null, errorCode = "ConcurrencyConflict", errorMessage = "Calendar changed." }
        });
        _sessions.Setup(client => client.AddTrainingOccurrencesAsync(_session.Id, It.IsAny<AddTrainingOccurrencesHttpRequest>()))
            .ThrowsAsync(refusal);
        var planning = Open();
        await EnterAsync(planning, 3);
        await PressAsync(planning, ".th-repeat-preview");

        await PressAsync(planning, ".th-repeat-save");

        planning.Find(".th-repeat-error").TextContent.Should().Contain("Calendar changed.");
        planning.FindAll(".th-repeat-date").Select(row => row.TextContent).Should().SatisfyRespectively(
            first => first.Should().Contain("25").And.Contain("Another occurrence overlaps."),
            second => second.Should().Contain("26").And.NotContain("overlaps"),
            last => last.Should().Contain("27").And.Contain("This time is already taken."));
        planning.FindAll(".th-repeat-edit").Should().HaveCount(3);
        _reloads.Should().Be(0);
        Shown().Should().BeEmpty();
    }

    /// <summary>One invalid time points at its own ticket. Fixing that ticket can then save the entire batch.</summary>
    [Fact]
    public async Task ADateRefusedAtConfirmationCanBeCorrectedAndRetried()
    {
        _sessions.Setup(client => client.GetOccurrencePreviewAsync(
            _session.Id, Thursday, Evening, TimeSpan.Zero, 2, "Consecutive")).ReturnsAsync(Preview(0, 1));
        var refusal = ApiExceptions.Refused(400, "Invalid local time.");
        refusal.Result.AdditionalProperties["domainErrors"] = JsonSerializer.SerializeToElement(new[]
        {
            new { itemIndex = 1, errorCode = "TrainingSession.LocalTimeDoesNotExist", errorMessage = "Invalid local time." }
        });
        _sessions.SetupSequence(client => client.AddTrainingOccurrencesAsync(_session.Id, It.IsAny<AddTrainingOccurrencesHttpRequest>()))
            .ThrowsAsync(refusal).Returns(Task.CompletedTask);
        var dialogs = Render<MudDialogProvider>();
        var planning = Open();
        await EnterAsync(planning, 2);
        await PressAsync(planning, ".th-repeat-preview");

        await EditSecondAsync(Thursday.AddDays(3).Date, TimeSpan.FromHours(2));
        await PressAsync(planning, ".th-repeat-save");

        planning.Find(".th-repeat-error").TextContent.Should().Contain("No dates were saved");
        planning.FindAll(".th-repeat-date")[1].TextContent.Should().Contain("02:00").And.Contain("Invalid local time.");
        _reloads.Should().Be(0);
        await EditSecondAsync(Thursday.AddDays(5).Date, Evening);
        await PressAsync(planning, ".th-repeat-save");
        planning.WaitForAssertion(() => _reloads.Should().Be(1));
        _sessions.Verify(client => client.AddTrainingOccurrencesAsync(_session.Id,
            It.Is<AddTrainingOccurrencesHttpRequest>(request => request.Occurrences[0].Day == Thursday
                && request.Occurrences[1].Day == Thursday.AddDays(5))), Times.Once);

        async Task EditSecondAsync(DateTime date, TimeSpan time)
        {
            await planning.InvokeAsync(() => planning.FindAll(".th-repeat-edit")[1].Click());
            dialogs.WaitForAssertion(() => dialogs.FindAll(".th-occurrence-confirm").Should().ContainSingle());
            var fields = dialogs.FindComponent<DayAndHoursFields>();
            await dialogs.InvokeAsync(() => fields.Instance.DayChanged.InvokeAsync(date));
            await dialogs.InvokeAsync(() => fields.Instance.StartsAtChanged.InvokeAsync(time));
            dialogs.Find(".th-occurrence-confirm").Click();
            planning.WaitForAssertion(() => planning.FindAll(".th-repeat-date .th-day-number")[1].TextContent
                .Should().Be(date.Day.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>Reject Sunday weekly anchors immediately, while consecutive dates can advance past a Sunday.</summary>
    [Fact]
    public async Task WeeklySundayAndInvalidCountsCannotRequestAPreview()
    {
        var planning = Open();
        await EnterAsync(planning, 0);
        await PressEnterAsync(planning);
        planning.Find(".th-repeat-preview").HasAttribute("disabled").Should().BeTrue();
        await EnterAsync(planning, 1001);
        planning.Find(".th-repeat-preview").HasAttribute("disabled").Should().BeTrue();
        await EnterAsync(planning, 1000);
        await planning.InvokeAsync(() => planning.FindComponent<DayAndHoursFields>().Instance.DayChanged
            .InvokeAsync(Thursday.AddDays(3).Date));
        planning.Find(".th-repeat-preview").HasAttribute("disabled").Should().BeFalse();
        planning.Find(".th-repeat-weekly input").Click();
        planning.Find(".th-repeat-sunday").TextContent.Should().Contain("another weekday");
        planning.Find(".th-repeat-preview").HasAttribute("disabled").Should().BeTrue();

        await PressEnterAsync(planning);

        _sessions.VerifyNoOtherCalls();
    }

    /// <summary>No partial preview can be confirmed. Starting over clears the tickets and preserves the inputs.</summary>
    [Fact]
    public async Task AnIncompletePreviewCanBeRetriedOrReplaced()
    {
        _sessions.SetupSequence(client => client.GetOccurrencePreviewAsync(
            _session.Id, Thursday, Evening, TimeSpan.Zero, 2, "Consecutive"))
            .ReturnsAsync(Preview())
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, "Check the times."))
            .ReturnsAsync(Preview(0, 1));
        var planning = Open();
        await EnterAsync(planning, 2);

        await PressAsync(planning, ".th-repeat-preview");
        planning.Find(".th-repeat-error").TextContent.Should().Contain("load all the dates");
        planning.FindAll(".th-repeat-save").Should().BeEmpty();
        await PressAsync(planning, ".th-repeat-preview");
        planning.Find(".th-repeat-error").TextContent.Should().Contain("Check the times.");
        await PressAsync(planning, ".th-repeat-preview");
        await PressAsync(planning, ".th-repeat-start-over");

        planning.FindAll(".th-repeat-date, .th-repeat-error").Should().BeEmpty();
        planning.FindComponent<DayAndHoursFields>().Instance.Day.Should().Be(Thursday.Date);
        VerifyNoWrite();
    }

    /// <summary>The first conflict can be on a later page. The trainer can still review the first page.</summary>
    [Fact]
    public async Task AConflictBeyondTheFirstPageOpensTheAffectedPage()
    {
        var preview = Preview([.. Enumerable.Range(0, 11).Select(week => week * 7)]);
        preview.Occurrences[^1].Occupied = true;
        _sessions.Setup(client => client.GetOccurrencePreviewAsync(
            _session.Id, Thursday, Evening, TimeSpan.Zero, 11, "Weekly")).ReturnsAsync(preview);
        var planning = Open();
        await EnterAsync(planning, 11);
        planning.Find(".th-repeat-weekly input").Click();
        await PressAsync(planning, ".th-repeat-preview");

        planning.FindAll(".th-repeat-date").Should().ContainSingle();
        planning.Find(".th-repeat-conflict").TextContent.Should().Contain("already booked");
        await planning.InvokeAsync(() => planning.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(1));

        planning.FindAll(".th-repeat-date").Should().HaveCount(10);
        planning.FindAll(".th-repeat-conflict").Should().BeEmpty();
        VerifyNoWrite();
    }

    /// <summary>The trainer can leave a slow read. Its late answer cannot replace a new selection.</summary>
    [Fact]
    public async Task APreviewThatArrivesAfterCancelCannotReplaceTheNextOne()
    {
        var pending = new TaskCompletionSource<OccurrencePreviewHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _sessions.SetupSequence(client => client.GetOccurrencePreviewAsync(
            _session.Id, Thursday, Evening, TimeSpan.Zero, 2, "Consecutive"))
            .Returns(pending.Task).ReturnsAsync(Preview(5, 6));
        var planning = Open();
        await EnterAsync(planning, 2);
        var oldRead = planning.InvokeAsync(() => planning.Find(".th-repeat-preview").ClickAsync(new MouseEventArgs()));
        planning.WaitForAssertion(() => planning.FindAll(".th-repeat-busy").Should().ContainSingle());
        await PressAsync(planning, ".th-repeat-cancel");
        planning.Find(".th-planning-repeat").Click();
        await EnterAsync(planning, 2);
        await PressAsync(planning, ".th-repeat-preview");

        pending.SetResult(Preview(0, 1));
        await oldRead;

        planning.FindAll(".th-repeat-date .th-day-number").Select(day => day.TextContent).Should().Equal("30", "31");
        VerifyNoWrite();
    }

    /// <summary>A second confirmation cannot race the first. An outage leaves the tickets available.</summary>
    [Fact]
    public async Task SavingDisablesActionsUntilTheServerAnswers()
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _sessions.Setup(client => client.GetOccurrencePreviewAsync(
            _session.Id, Thursday, Evening, TimeSpan.Zero, 2, "Consecutive")).ReturnsAsync(Preview(0, 1));
        _sessions.Setup(client => client.AddTrainingOccurrencesAsync(_session.Id, It.IsAny<AddTrainingOccurrencesHttpRequest>()))
            .Returns(pending.Task);
        var planning = Open();
        await EnterAsync(planning, 2);
        await PressAsync(planning, ".th-repeat-preview");

        var saving = planning.InvokeAsync(() => planning.Find(".th-repeat-save").ClickAsync(new MouseEventArgs()));
        planning.WaitForAssertion(() => planning.FindAll(".th-repeat-busy").Should().ContainSingle());
        planning.FindAll(".th-repeat-save, .th-repeat-cancel, .th-repeat-edit").Should()
            .OnlyContain(button => button.HasAttribute("disabled"));
        pending.SetException(ApiExceptions.Unreachable());
        await saving;

        planning.Find(".th-repeat-error").TextContent.Should().Contain("could not be sent");
        planning.Find(".th-repeat-save").HasAttribute("disabled").Should().BeFalse();
        planning.FindAll(".th-repeat-date").Should().HaveCount(2);
        _reloads.Should().Be(0);
    }

    /// <summary>A stale session or lost write access displays a localized explanation.</summary>
    /// <param name="status">The refusal status.</param>
    /// <param name="message">The sentence the trainer reads.</param>
    [Theory]
    [InlineData(403, "Suspended accounts cannot make changes.")]
    [InlineData(404, "This session does not exist, or is not yours.")]
    public async Task AReadRefusalShowsTheReason(int status, string message)
    {
        _sessions.Setup(client => client.GetOccurrencePreviewAsync(
            _session.Id, Thursday, Evening, TimeSpan.Zero, 2, "Consecutive")).ThrowsAsync(ApiExceptions.Bare(status));
        var planning = Open();
        await EnterAsync(planning, 2);

        await PressAsync(planning, ".th-repeat-preview");

        planning.Find(".th-repeat-error").TextContent.Trim().Should().Be(message);
        VerifyNoWrite();
    }

    private IRenderedComponent<SessionPlanning> Open()
    {
        var planning = Render<SessionPlanning>(parameters => parameters
            .Add(view => view.Session, _session)
            .Add(view => view.Editable, true)
            .Add(view => view.Changed, () => _reloads++));
        planning.Find(".th-planning-repeat").Click();
        return planning;
    }

    /// <summary>Presses a button and waits for what it does, so the next line reads the answer.</summary>
    /// <remarks>
    /// A bare <c>Click()</c> returns at once when the renderer is busy elsewhere, such as closing the
    /// dialog of a corrected date, and the test then reads a page its own press has not reached yet.
    /// </remarks>
    private static Task PressAsync(IRenderedComponent<SessionPlanning> planning, string button) =>
        planning.InvokeAsync(() => planning.Find(button).ClickAsync(new MouseEventArgs()));

    private static async Task EnterAsync(IRenderedComponent<SessionPlanning> planning, int count)
    {
        await planning.InvokeAsync(() => planning.FindComponent<DayAndHoursFields>().Instance.DayChanged.InvokeAsync(Thursday.Date));
        await planning.InvokeAsync(() => planning.FindComponent<DayAndHoursFields>().Instance.StartsAtChanged.InvokeAsync(Evening));
        await planning.InvokeAsync(() => planning.FindComponent<DayAndHoursFields>().Instance.EndsAtChanged.InvokeAsync(TimeSpan.Zero));
        await planning.InvokeAsync(() => planning.FindComponent<MudNumericField<int?>>().Instance.ValueChanged.InvokeAsync(count));
    }

    private static OccurrencePreviewHttpResponse Preview(params int[] offsets) => new()
    {
        Occurrences = [.. offsets.Select(offset => new OccurrencePreviewItemHttpResponse { Day = Thursday.AddDays(offset) })]
    };

    private void VerifyNoWrite()
    {
        _sessions.Verify(client => client.AddTrainingOccurrencesAsync(It.IsAny<Guid>(), It.IsAny<AddTrainingOccurrencesHttpRequest>()), Times.Never);
        _sessions.Verify(client => client.PlanTrainingOccurrenceAsync(It.IsAny<Guid>(), It.IsAny<PlanTrainingOccurrenceHttpRequest>()), Times.Never);
        _reloads.Should().Be(0);
    }
}
