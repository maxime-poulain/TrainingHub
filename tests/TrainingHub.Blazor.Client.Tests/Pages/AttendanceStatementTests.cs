using System.Globalization;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Moq;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Account;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>The participant's printable copy of the attendance recorded for one enrollment.</summary>
public sealed class AttendanceStatementTests : ComponentTest
{
    private readonly Mock<IEnrollmentClient> _client = new();
    private readonly Guid _id = Guid.CreateVersion7();
    private static readonly DateTimeOffset Start = new(2027, 3, 15, 8, 0, 0, TimeSpan.Zero);

    /// <summary>Register the generated client used by the member page.</summary>
    public AttendanceStatementTests() => Services.AddSingleton(_client.Object);

    /// <summary>Only the statement article goes to the isolated print document.</summary>
    [Theory]
    [InlineData("en", "Attendance statement", "Present", "Late")]
    [InlineData("fr", "Attestation de présence", "Présent", "En retard")]
    [InlineData("ru", "Справка о посещении", "Присутствует", "Опоздал")]
    public void OwnerCanPrintTheLocalizedStatement(string culture, string title, string present, string late)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            _client.Setup(client => client.GetEnrollmentByIdAsync(_id)).ReturnsAsync(Issued());
            var module = JSInterop.SetupModule("./exclusion.js");
            module.SetupVoid("printDocument", _ => true).SetVoidResult();

            var page = Render<AttendanceStatement>(parameters => parameters.Add(view => view.EnrollmentId, _id));

            var statement = page.Find(".th-statement").TextContent;
            statement.Should().Contain(title).And.Contain("Ada Lovelace").And.Contain("Workshop")
                .And.Contain("R123").And.Contain(SessionTimes.Day(Start.AddDays(2)))
                .And.Contain(SessionTimes.Time(Start)).And.Contain(present).And.Contain(late)
                .And.NotContain("Private enrollment title");
            page.FindAll(".th-statement li").Should().HaveCount(2);
            page.Find(".th-statement-print").Click();
            module.VerifyInvoke("printDocument").Arguments.Single().Should().BeOfType<ElementReference>();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>A missing statement does not hide recorded marks or the limits of the evidence.</summary>
    [Theory]
    [InlineData("en", "Participation summary", "Absent: 3", "Attendance unknown: 4", "minutes")]
    [InlineData("fr", "Bilan de participation", "Absences : 3", "Présence inconnue : 4", "minutes")]
    [InlineData("ru", "Сводка посещаемости", "Пропуски: 3", "Нет данных о посещении: 4", "минутах")]
    public void SummaryIsAvailableWithoutAStatement(string culture, string title, string absent,
        string unknown, string minutes)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            _client.Setup(client => client.GetEnrollmentByIdAsync(_id)).ReturnsAsync(new EnrollmentHttpResponse
            {
                AgreedTitle = "Workshop",
                Participation = new EnrollmentParticipationSummaryHttpResponse
                {
                    Present = 1,
                    Late = 2,
                    Absent = 3,
                    Unknown = 4,
                    Undelivered = 5,
                    Pending = 6,
                    Interrupted = 2
                }
            });

            var page = Render<AttendanceStatement>(parameters => parameters.Add(view => view.EnrollmentId, _id));

            page.Find(".th-participation").TextContent.Should().Contain(title).And.Contain("Workshop");
            page.Find(".th-participation-marks").TextContent.Should().Contain("1").And.Contain("2").And.Contain(absent);
            page.Find(".th-participation-unmarked").TextContent.Should().Contain(unknown).And.Contain("5").And.Contain("6");
            page.Find(".th-participation-interrupted").TextContent.Should().Contain("2");
            page.Find(".th-participation-minutes").TextContent.Should().Contain(minutes).And.NotContain("0");
            page.FindAll(".th-statement-empty").Should().ContainSingle();
            page.FindAll(".th-statement-print").Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>One read updates both views while keeping the summary outside the printable article.</summary>
    [Fact]
    public void RefreshReplacesAnAbsenceAfterCorrection()
    {
        _client.SetupSequence(client => client.GetEnrollmentByIdAsync(_id))
            .ReturnsAsync(new EnrollmentHttpResponse { Participation = new EnrollmentParticipationSummaryHttpResponse { Absent = 1 } })
            .ReturnsAsync(Issued());

        var page = Render<AttendanceStatement>(parameters => parameters.Add(view => view.EnrollmentId, _id));
        page.Find(".th-participation-marks").TextContent.Should().Contain("Absent: 1");
        page.Find(".th-participation-refresh").Click();

        page.WaitForAssertion(() => page.Find(".th-participation-marks").TextContent.Should()
            .Contain("Present: 1").And.Contain("Late: 1").And.Contain("Absent: 0"));
        page.FindAll(".th-participation-interrupted").Should().BeEmpty();
        page.FindAll(".th-statement").Should().ContainSingle();
        page.FindAll(".th-statement .th-participation").Should().BeEmpty();
        page.FindAll(".th-statement-print").Should().ContainSingle();
    }

    /// <summary>Without evidence the participant sees why there is no print action.</summary>
    [Fact]
    public void MissingEvidenceExplainsWhyNoStatementIsAvailable()
    {
        _client.Setup(client => client.GetEnrollmentByIdAsync(_id)).ReturnsAsync(new EnrollmentHttpResponse());

        var page = Render<AttendanceStatement>(parameters => parameters.Add(view => view.EnrollmentId, _id));

        page.Find(".th-statement-empty").TextContent.Should().Contain("No statement is available");
        page.FindAll(".th-statement-print").Should().BeEmpty();
    }

    /// <summary>Changing enrollment while a read is pending leaves a refusal free of the previous participant's data.</summary>
    [Fact]
    public async Task EarlierResponseCannotReplaceARefusal()
    {
        var pending = new TaskCompletionSource<EnrollmentHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _client.Setup(client => client.GetEnrollmentByIdAsync(_id)).Returns(pending.Task);
        var other = Guid.CreateVersion7();
        _client.Setup(client => client.GetEnrollmentByIdAsync(other))
            .ThrowsAsync(new ApiException("Not found", 404, null, new Dictionary<string, IEnumerable<string>>(), null));

        var page = Render<AttendanceStatement>(parameters => parameters.Add(view => view.EnrollmentId, _id));
        page.FindAll(".th-statement-loading").Should().ContainSingle();
        page.Render(parameters => parameters.Add(view => view.EnrollmentId, other));
        page.WaitForAssertion(() => page.FindAll(".th-statement-error").Should().ContainSingle());
        await page.InvokeAsync(() => pending.SetResult(Issued()));

        page.FindAll(".th-participation").Should().BeEmpty();
        page.FindAll(".th-statement").Should().BeEmpty();
        page.FindAll(".th-statement-print").Should().BeEmpty();
    }

    /// <summary>An unavailable print dialog leaves the statement readable.</summary>
    [Fact]
    public void PrintFailurePreservesTheStatement()
    {
        _client.Setup(client => client.GetEnrollmentByIdAsync(_id)).ReturnsAsync(Issued());
        var module = JSInterop.SetupModule("./exclusion.js");
        module.SetupVoid("printDocument", _ => true).SetException(new JSException("Blocked"));

        var page = Render<AttendanceStatement>(parameters => parameters.Add(view => view.EnrollmentId, _id));
        page.Find(".th-statement-print").Click();

        page.WaitForAssertion(() => page.FindAll(".th-statement-print-error").Should().ContainSingle());
        page.Find(".th-statement").TextContent.Should().Contain("Ada Lovelace");
    }

    private static EnrollmentHttpResponse Issued() => new()
    {
        AgreedTitle = "Private enrollment title",
        Participation = new EnrollmentParticipationSummaryHttpResponse { Present = 1, Late = 1 },
        Statement = new AttendanceStatementHttpResponse
        {
            ParticipantName = "Ada Lovelace",
            TrainingTitle = "Workshop",
            IssuedAt = Start.AddDays(2),
            Revision = "R123",
            Occurrences =
            [
                new AttestedOccurrenceHttpResponse { StartsAt = Start, Mark = "Present" },
                new AttestedOccurrenceHttpResponse { StartsAt = Start.AddDays(1), Mark = "Late" }
            ]
        }
    };
}
