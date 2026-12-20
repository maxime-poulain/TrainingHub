using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Pages.Administration;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages.Administration;

/// <summary>Attendance corrections begin with a participant, never a roster.</summary>
public sealed class AttendanceAdministrationTests : ComponentTest
{
    private readonly Mock<IAttendanceAdministrationClient> _client = new();
    private readonly Guid _participantId = Guid.CreateVersion7();
    private readonly Guid _occurrenceId = Guid.CreateVersion7();
    private readonly Guid _enrollmentId = Guid.CreateVersion7();

    /// <summary>Two namesakes with different addresses and a single selected attendance history.</summary>
    public AttendanceAdministrationTests()
    {
        Services.AddSingleton(_client.Object);
        _client.Setup(client => client.SearchParticipantsAsync("Ada", "Lovelace", 1, 10))
            .ReturnsAsync(new PagedHttpResponseOfAttendanceParticipantHttpResponse
            {
                Page = 1,
                TotalPages = 2,
                Items =
                [
                    Person(Guid.CreateVersion7(), "other@example.org"),
                    Person(_participantId, "ada@example.org")
                ]
            });
        _client.Setup(client => client.GetParticipantMarksAsync(_participantId, 1, 10))
            .ReturnsAsync(History("Late"));
    }

    /// <summary>Search requires both names. Only the chosen participant's entries appear.</summary>
    [Fact]
    public async Task SearchDisambiguatesByEmailAndDropsStaleMatches()
    {
        var page = Render<AttendanceAdministration>();
        await TypeAsync(page, 0, " Lovelace ");
        page.Find(".th-person-search").HasAttribute("disabled").Should().BeTrue();
        _client.VerifyNoOtherCalls();
        await TypeAsync(page, 1, " Ada ");
        page.Find(".th-person-search").Click();
        page.Markup.Should().Contain("other@example.org").And.Contain("ada@example.org");
        page.FindAll(".th-person-select")[1].Click();

        page.Markup.Should().NotContain("other@example.org").And.Contain("Software design")
            .And.Contain("Training title unavailable");
        page.FindAll(".th-person-day").Should().HaveCount(2);
        page.FindAll(".th-mark-edit").Should().ContainSingle();
        page.Find(".th-person-back").Click();
        page.FindAll(".th-person-select").Should().HaveCount(2);
        await TypeAsync(page, 1, "Another");
        page.FindAll(".th-person-select").Should().BeEmpty();
    }

    /// <summary>The administrator cannot submit the current mark, a first mark or an empty reason.</summary>
    [Fact]
    public async Task ConfirmationCarriesTheReviewedMarkAndTrimmedReason()
    {
        _client.SetupSequence(client => client.GetParticipantMarksAsync(_participantId, 1, 10))
            .ReturnsAsync(History("Late")).ReturnsAsync(History("Absent"));
        var page = await OpenAsync();
        page.Find(".th-mark-edit").Click();
        page.FindAll(".th-replace-Late, .th-replace-NotRecorded").Should().BeEmpty();
        page.Find(".th-replace-Absent").Click();
        await TypeAsync(page, 0, "   ");
        page.Find(".th-mark-confirm").HasAttribute("disabled").Should().BeTrue();
        await TypeAsync(page, 0, new string('x', 501));
        page.Find(".th-mark-confirm").HasAttribute("disabled").Should().BeTrue();
        await TypeAsync(page, 0, "  Checked the register.  ");
        page.Find(".th-mark-confirm").Click();

        _client.Verify(client => client.CorrectMarkAsync(_occurrenceId, _enrollmentId,
            It.Is<CorrectAttendanceMarkHttpRequest>(body => body.Mark == "Absent" && body.ExpectedMark == "Late"
                && body.Reason == "Checked the register.")), Times.Once);
        page.Find(".th-mark-notice").TextContent.Should().Contain("Attendance corrected");
        page.Find(".th-person-day").TextContent.Should().Contain("Absent");
        page.FindAll(".th-mark-confirm").Should().BeEmpty();
        page.Markup.Should().NotContain("Checked the register.");
    }

    /// <summary>A conflicting write cannot be retried against the stale entry.</summary>
    [Fact]
    public async Task ConflictDiscardsTheEditorAndReloads()
    {
        _client.SetupSequence(client => client.GetParticipantMarksAsync(_participantId, 1, 10))
            .ReturnsAsync(History("Late")).ReturnsAsync(History("Absent"));
        _client.Setup(client => client.CorrectMarkAsync(_occurrenceId, _enrollmentId,
                It.IsAny<CorrectAttendanceMarkHttpRequest>()))
            .ThrowsAsync(ApiExceptions.Refused(409, "Conflict"));
        var page = await OpenAsync();
        await SubmitAsync(page);

        page.Find(".th-mark-notice").TextContent.Should().Contain("record changed");
        page.Find(".th-person-day").TextContent.Should().Contain("Absent");
        page.FindAll(".th-mark-confirm").Should().BeEmpty();
    }

    /// <summary>A refusal keeps the reason available until the administrator cancels.</summary>
    [Fact]
    public async Task RefusalShowsTheProblemAndAllowsCancellation()
    {
        _client.Setup(client => client.CorrectMarkAsync(_occurrenceId, _enrollmentId,
                It.IsAny<CorrectAttendanceMarkHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, "Invalid reason."));
        var page = await OpenAsync();
        await SubmitAsync(page);

        page.Find(".th-mark-error").TextContent.Should().Contain("Invalid reason.");
        page.Find(".th-mark-cancel").Click();
        page.FindAll(".th-mark-error, .th-mark-confirm").Should().BeEmpty();
    }

    /// <summary>Paging either list uses its own query and empty state.</summary>
    [Fact]
    public async Task PagesAreScopedToTheCurrentSelection()
    {
        _client.Setup(client => client.GetParticipantMarksAsync(_participantId, 2, 10))
            .ReturnsAsync(new PagedHttpResponseOfParticipantMarkHttpResponse());
        _client.Setup(client => client.SearchParticipantsAsync("Ada", "Lovelace", 2, 10))
            .ReturnsAsync(new PagedHttpResponseOfAttendanceParticipantHttpResponse());
        var page = await OpenAsync();
        await NextAsync(page);
        page.Markup.Should().Contain("No attendance entries");
        page.Find(".th-person-back").Click();
        await NextAsync(page);
        page.Markup.Should().Contain("No participants match");
    }

    /// <summary>An unreachable service is not an empty attendance record.</summary>
    [Fact]
    public async Task FailedReadHasItsOwnError()
    {
        _client.Setup(client => client.GetParticipantMarksAsync(_participantId, 1, 10))
            .ThrowsAsync(ApiExceptions.Unreachable());
        var page = await OpenAsync();
        page.Find(".th-mark-error").TextContent.Should().Contain("Please try again");
        page.Markup.Should().NotContain("No attendance entries");
    }

    private async Task<IRenderedComponent<AttendanceAdministration>> OpenAsync()
    {
        var page = Render<AttendanceAdministration>();
        await TypeAsync(page, 0, "Lovelace");
        await TypeAsync(page, 1, "Ada");
        page.Find(".th-person-search").Click();
        page.FindAll(".th-person-select")[1].Click();
        return page;
    }

    private static async Task SubmitAsync(IRenderedComponent<AttendanceAdministration> page)
    {
        page.Find(".th-mark-edit").Click();
        page.Find(".th-replace-Present").Click();
        await TypeAsync(page, 0, "Checked with reception.");
        page.Find(".th-mark-confirm").Click();
    }

    private static Task TypeAsync(IRenderedComponent<AttendanceAdministration> page, int index, string value) =>
        page.InvokeAsync(() => page.FindComponents<MudTextField<string>>()[index].Instance.ValueChanged.InvokeAsync(value));

    private static Task NextAsync(IRenderedComponent<AttendanceAdministration> page) =>
        page.InvokeAsync(() => page.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));

    private static AttendanceParticipantHttpResponse Person(Guid id, string email) =>
        new() { ParticipantId = id, Firstname = "Ada", Lastname = "Lovelace", Email = email };

    private PagedHttpResponseOfParticipantMarkHttpResponse History(string mark)
    {
        var start = DateTimeOffset.UtcNow.AddDays(-1);
        return new PagedHttpResponseOfParticipantMarkHttpResponse
        {
            Page = 1,
            TotalPages = 2,
            Items =
            [
                new ParticipantMarkHttpResponse
                {
                    TrainingOccurrenceId = _occurrenceId, EnrollmentId = _enrollmentId, TrainingTitle = "Software design",
                    Mark = mark, CanCorrect = true, StartsAt = start, EndsAt = start.AddHours(1)
                },
                new ParticipantMarkHttpResponse
                {
                    TrainingOccurrenceId = Guid.CreateVersion7(), EnrollmentId = _enrollmentId,
                    Mark = "NotRecorded", CanCorrect = false, StartsAt = start.AddDays(-1), EndsAt = start.AddHours(-23)
                }
            ]
        };
    }

    /// <summary>Reviewing a duration needs no attendance marks and rechecks the value after a race.</summary>
    [Theory]
    [InlineData(false, null)]
    [InlineData(true, 25)]
    public async Task DisputedTeachingTime_ReloadsAfterConfirmationOrConflict(bool conflict, int? previous)
    {
        var day = new DateTimeOffset(2027, 3, 15, 0, 0, 0, TimeSpan.Zero);
        PagedHttpResponseOfTeachingTimeHttpResponse TimesFor(int? minutes) => new()
        {
            Page = 1,
            TotalPages = 1,
            Items =
            [
                new TeachingTimeHttpResponse
                {
                    TrainingOccurrenceId = _occurrenceId,
                    TrainingSessionId = Guid.CreateVersion7(),
                    StartsAt = day.AddHours(8),
                    EndsAt = day.AddHours(9),
                    TaughtMinutes = minutes,
                    Kind = previous.HasValue ? "Interrupted" : "PresumedGiven"
                }
            ]
        };
        _client.SetupSequence(client => client.GetTeachingTimesAsync(day, 1, 10))
            .ReturnsAsync(TimesFor(previous)).ReturnsAsync(TimesFor(conflict ? 55 : 30));
        if (conflict)
        {
            _client.Setup(client => client.CorrectTaughtMinutesAsync(_occurrenceId, It.IsAny<CorrectTaughtMinutesHttpRequest>()))
                .ThrowsAsync(ApiExceptions.Refused(409, "Conflict"));
        }

        var page = Render<AttendanceAdministration>();
        page.Find(".th-teaching-review").Click();
        await page.InvokeAsync(() => page.FindComponent<MudDatePicker>().Instance.DateChanged.InvokeAsync(day.Date));
        page.Find(".th-teaching-search").Click();
        page.Find(".th-teaching-edit").Click();
        await page.InvokeAsync(() => page.FindComponent<MudNumericField<int?>>().Instance.ValueChanged.InvokeAsync(30));
        page.Find(".th-teaching-confirm").HasAttribute("disabled").Should().BeTrue();
        await page.InvokeAsync(() => page.FindComponents<MudTextField<string>>()
            .Single(component => component.Instance.Class == "th-teaching-reason")
            .Instance.ValueChanged.InvokeAsync("  Instructor confirmed  "));
        page.Find(".th-teaching-confirm").Click();

        _client.Verify(client => client.CorrectTaughtMinutesAsync(_occurrenceId,
            It.Is<CorrectTaughtMinutesHttpRequest>(body =>
                body.Minutes == 30 && body.ExpectedMinutes == previous && body.Reason == "Instructor confirmed")), Times.Once);
        page.Find(".th-time-reviewed").TextContent.Should().Contain(conflict ? "55 min" : "30 min");
        page.Find(".th-teaching-notice").TextContent.Should().Contain(conflict ? "changed" : "updated");
        page.FindAll(".th-teaching-confirm").Should().BeEmpty();
    }

    /// <summary>The administrator can distinguish a failed search from a date with no eligible sheet.</summary>
    [Fact]
    public async Task FailedTeachingTimeSearchCanBeRetried()
    {
        _client.SetupSequence(client => client.GetTeachingTimesAsync(It.IsAny<DateTimeOffset>(), 1, 10))
            .ThrowsAsync(ApiExceptions.Unreachable()).ReturnsAsync(new PagedHttpResponseOfTeachingTimeHttpResponse());
        var page = Render<AttendanceAdministration>();
        page.Find(".th-teaching-review").Click();
        await page.InvokeAsync(() => page.FindComponent<MudDatePicker>().Instance.DateChanged.InvokeAsync(new DateTime(2027, 3, 15)));
        page.Find(".th-teaching-search").Click();
        page.Find(".th-teaching-notice").TextContent.Should().Contain("Please try again");
        page.Find(".th-teaching-search").Click();
        page.Markup.Should().Contain("No teaching times");
        page.FindAll(".th-teaching-notice").Should().BeEmpty();
    }
}
