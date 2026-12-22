using System.Globalization;
using System.Reflection;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Authorization;
using TrainingHub.Blazor.Client.Pages.Account;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>One private calendar for attendance and teaching in Brussels time.</summary>
public sealed class PersonalCalendarTests : ComponentTest
{
    private static readonly DateTimeOffset Saturday = new(2030, 3, 30, 8, 0, 0, TimeSpan.Zero);
    private readonly Mock<IPersonalCalendarClient> _calendar = new();

    /// <summary>Substitute only the member's calendar client.</summary>
    public PersonalCalendarTests() => Services.AddSingleton(_calendar.Object);

    /// <summary>A member needs no trainer claim to see their own commitments.</summary>
    [Fact]
    public void DirectAccessRequiresMembership() =>
        typeof(PersonalCalendar).GetCustomAttributes<AuthorizeAttribute>().Select(attribute => attribute.Policy)
            .Should().Equal(SessionPolicies.Member);

    /// <summary>A failed page never leaves partial availability on screen. Refresh reads again from the start.</summary>
    [Fact]
    public void AFailedSecondPageOffersAFreshRead()
    {
        var response = new TaskCompletionSource<PagedHttpResponseOfPersonalCalendarEntryHttpResponse>();
        _calendar.Setup(client => client.GetPersonalCalendarAsync(1, 100)).Returns(response.Task);
        _calendar.Setup(client => client.GetPersonalCalendarAsync(2, 100)).ThrowsAsync(ApiExceptions.Bare(403));

        var page = Render<PersonalCalendar>();
        page.FindAll(".th-commitments-loading").Should().ContainSingle();
        page.Find(".th-commitments-refresh").HasAttribute("disabled").Should().BeTrue();
        response.SetResult(new() { Items = [Entry(Saturday)], TotalPages = 2 });

        page.WaitForAssertion(() => page.FindAll(".th-commitments-error").Should().ContainSingle());
        page.FindAll(".th-commitment").Should().BeEmpty();
        Listing();
        page.Find(".th-commitments-refresh").Click();
        page.WaitForAssertion(() => page.FindAll(".th-commitments-empty").Should().ContainSingle());
        page.FindAll(".th-commitments-error").Should().BeEmpty();
    }

    /// <summary>Same-day commitments remain separate across pages and link to the right workspace.</summary>
    [Fact]
    public void DistinctCommitmentsAndPendingDatesKeepTheirOwnDetails()
    {
        var attending = Entry(Saturday);
        attending.IsReplacement = true;
        attending.Overlaps = true;
        var teaching = Entry(Saturday.AddMinutes(30), teaching: true);
        teaching.IsReplacement = true;
        teaching.Overlaps = true;
        var pending = Entry(null, teaching: true);
        _calendar.Setup(client => client.GetPersonalCalendarAsync(1, 100))
            .ReturnsAsync(new PagedHttpResponseOfPersonalCalendarEntryHttpResponse { Items = [attending], TotalPages = 2 });
        _calendar.Setup(client => client.GetPersonalCalendarAsync(2, 100))
            .ReturnsAsync(new PagedHttpResponseOfPersonalCalendarEntryHttpResponse { Items = [teaching, pending], TotalPages = 2 });

        var page = Render<PersonalCalendar>();
        var rows = page.FindAll(".th-commitment");

        rows.Should().HaveCount(3);
        rows[0].TextContent.Should().Contain("09:00").And.Contain("Attending a class taught by a replacement").And.Contain("Remote").And.NotContain("Namur");
        rows[1].TextContent.Should().Contain("09:30").And.Contain("Teaching as a replacement").And.Contain("Namur");
        page.FindAll(".th-commitment-overlap").Should().HaveCount(2);
        page.FindAll(".th-commitment-title").Select(link => link.GetAttribute("href")).Should().Equal(
            $"/account/enrollments/{attending.EnrollmentId}", $"/replacements#occurrence-{teaching.TrainingOccurrenceId}",
            $"/sessions/{pending.TrainingSessionId}#occurrence-{pending.TrainingOccurrenceId}");
        rows[2].QuerySelectorAll(".th-day").Should().BeEmpty();

        pending.StartsAt = Saturday.AddDays(1);
        pending.EndsAt = pending.StartsAt.Value.AddHours(1);
        Listing(pending);
        page.Find(".th-commitments-refresh").Click();
        page.FindAll(".th-commitment").Should().ContainSingle();
        page.Find(".th-day").TextContent.Should().Contain("10:00");
        page.Markup.Should().NotContain("Awaiting a new date");
    }

    /// <summary>An overlap and a short trip are two different problems, each with its own warning.</summary>
    [Fact]
    public void ShortTripsAreShownApartFromOverlaps()
    {
        var overlapping = Entry(Saturday);
        overlapping.Overlaps = true;
        var traveling = Entry(Saturday.AddHours(3), teaching: true);
        traveling.ShortTrip = true;
        Listing(overlapping, traveling, Entry(Saturday.AddDays(2)));

        var rows = Render<PersonalCalendar>().FindAll(".th-commitment");

        rows[0].QuerySelectorAll(".th-commitment-overlap").Should().ContainSingle();
        rows[0].QuerySelectorAll(".th-commitment-travel").Should().BeEmpty();
        rows[1].QuerySelectorAll(".th-commitment-overlap").Should().BeEmpty();
        rows[1].QuerySelectorAll(".th-commitment-travel").Should().ContainSingle()
            .Which.TextContent.Should().Contain("Less than 60 minutes");
        rows[2].QuerySelectorAll(".th-commitment-overlap, .th-commitment-travel").Should().BeEmpty();
    }

    /// <summary>ENR-80, CAL-12. A class that makes up another is marked so, and leads to the enrollment that missed it.</summary>
    [Theory]
    [InlineData("en", "Make-up class")]
    [InlineData("fr", "Séance de rattrapage")]
    [InlineData("ru", "Занятие для отработки")]
    public void AMakeUpClass_IsMarkedSo_AndLeadsToItsEnrollment(string language, string marker)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            var guest = Entry(Saturday);
            guest.IsMakeUp = true;
            guest.EnrollmentId = Guid.CreateVersion7();
            Listing(guest, Entry(Saturday.AddDays(7)));

            var rows = Render<PersonalCalendar>().FindAll(".th-commitment");

            rows[0].QuerySelector(".th-commitment-make-up")!.TextContent.Trim().Should().Be(marker);
            rows[0].QuerySelector(".th-commitment-title")!.GetAttribute("href").Should().Be($"/account/enrollments/{guest.EnrollmentId}");
            rows[1].QuerySelectorAll(".th-commitment-make-up").Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>ENR-70, CAL-12. A class missed on break stays a commitment, marked so beside its date.</summary>
    [Theory]
    [InlineData("en", "On break")]
    [InlineData("fr", "En pause")]
    [InlineData("ru", "Перерыв в обучении")]
    public void AClassOnBreak_StaysInTheCalendar_MarkedSo(string language, string marker)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            var missed = Entry(Saturday);
            missed.OnBreak = true;
            Listing(missed, Entry(Saturday.AddDays(7)));

            var rows = Render<PersonalCalendar>().FindAll(".th-commitment");

            rows.Should().HaveCount(2);
            rows[0].QuerySelector(".th-commitment-break")!.TextContent.Trim().Should().Be(marker);
            rows[0].QuerySelectorAll(".th-day").Should().ContainSingle();
            rows[1].QuerySelectorAll(".th-commitment-break").Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>The file goes to the browser as the server wrote it, one download at a time.</summary>
    [Fact]
    public void ExportHandsTheFileToTheBrowser()
    {
        Listing();
        var answer = new TaskCompletionSource<FileResponse>();
        _calendar.Setup(client => client.GetPersonalCalendarExportAsync()).Returns(answer.Task);
        var saving = JSInterop.SetupModule("./calendar-file.js").SetupVoid("saveCalendar", _ => true).SetVoidResult();

        var page = Render<PersonalCalendar>();
        page.FindAll(".th-commitments-empty").Should().ContainSingle("a canceled class may still have to leave the member's own calendar");
        page.Find(".th-commitments-export").Click();
        page.Find(".th-commitments-export").HasAttribute("disabled").Should().BeTrue();
        using var content = new MemoryStream("BEGIN:VCALENDAR"u8.ToArray());
        answer.SetResult(new FileResponse(200, new Dictionary<string, IEnumerable<string>>(), content, null, null));

        page.WaitForAssertion(() => saving.Invocations.Should().ContainSingle().Which.Arguments[0].Should().Be("my-commitments.ics"));
        page.WaitForAssertion(() => page.Find(".th-commitments-export").HasAttribute("disabled").Should().BeFalse());
        page.FindAll(".th-commitments-export-nothing, .th-commitments-export-failed").Should().BeEmpty();
    }

    /// <summary>Nothing to export is no failure, and a failure says what to do. Trying again clears both.</summary>
    [Fact]
    public void ExportSaysWhenThereIsNothingAndWhenItFailed()
    {
        Listing(Entry(Saturday));
        _calendar.SetupSequence(client => client.GetPersonalCalendarExportAsync())
            .ThrowsAsync(ApiExceptions.Bare(204))
            .ThrowsAsync(ApiExceptions.Bare(500));

        var page = Render<PersonalCalendar>();
        page.Find(".th-commitments-export").Click();
        page.WaitForAssertion(() => page.Find(".th-commitments-export-nothing").TextContent.Should().Contain("no class"));
        page.Find(".th-commitments-export").Click();

        page.WaitForAssertion(() => page.Find(".th-commitments-export-failed").TextContent.Should().Contain("Try again"));
        page.FindAll(".th-commitments-export-nothing").Should().BeEmpty();
        page.FindAll(".th-commitment").Should().ContainSingle("the list does not depend on the file");
    }

    /// <summary>The day filter includes both bounds in Brussels. A pending class still follows the role filter.</summary>
    [Fact]
    public async Task FilteringUsesLocalDaysAndKeepsUndatedCommitments()
    {
        Listing(Entry(Saturday), Entry(Saturday.AddHours(15), teaching: true), Entry(null));
        var page = Render<PersonalCalendar>();
        var dates = page.FindComponents<MudDatePicker>();
        var role = page.FindComponent<MudRadioGroup<string>>();
        var sunday = new DateTime(2030, 3, 31);

        await page.InvokeAsync(() => dates[0].Instance.DateChanged.InvokeAsync(sunday));
        await page.InvokeAsync(() => dates[1].Instance.DateChanged.InvokeAsync(sunday));
        page.FindAll(".th-commitment").Should().HaveCount(2);
        page.Find(".th-day").TextContent.Should().Contain("00:00");

        await page.InvokeAsync(() => role.Instance.ValueChanged.InvokeAsync("Trainer"));
        page.FindAll(".th-commitment").Should().ContainSingle();
        await page.InvokeAsync(() => dates[1].Instance.DateChanged.InvokeAsync(sunday.AddDays(-1)));
        page.FindAll(".th-commitments-range").Should().ContainSingle();
        await page.InvokeAsync(() => dates[0].Instance.DateChanged.InvokeAsync(null));
        page.FindAll(".th-commitments-none").Should().ContainSingle();
        page.Find(".th-commitments-clear").Click();
        page.FindAll(".th-commitment").Should().HaveCount(3);
    }

    /// <summary>The pending section never displays an obsolete time, in any supported language.</summary>
    [Theory]
    [InlineData("en", "Awaiting a new date")]
    [InlineData("fr", "En attente d’une nouvelle date")]
    [InlineData("ru", "Ожидается новая дата")]
    public void PendingDatesHaveALocalizedHeading(string language, string heading)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
            Listing(Entry(null));
            var page = Render<PersonalCalendar>();
            page.Find(".th-cue-label").TextContent.Trim().Should().Be(heading);
            page.FindAll(".th-day").Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    private void Listing(params PersonalCalendarEntryHttpResponse[] entries) =>
        _calendar.Setup(client => client.GetPersonalCalendarAsync(1, 100))
            .ReturnsAsync(new PagedHttpResponseOfPersonalCalendarEntryHttpResponse { Items = [.. entries], TotalPages = 1 });

    private static PersonalCalendarEntryHttpResponse Entry(DateTimeOffset? start, bool teaching = false) => new()
    {
        TrainingSessionId = Guid.CreateVersion7(),
        TrainingOccurrenceId = Guid.CreateVersion7(),
        TrainingTitle = "Practical DDD",
        EnrollmentId = teaching ? null : Guid.CreateVersion7(),
        Role = teaching ? "Trainer" : "Participant",
        Mode = "Hybrid",
        Seat = teaching ? null : "Remote",
        City = "Namur",
        StartsAt = start,
        EndsAt = start?.AddHours(1)
    };
}
