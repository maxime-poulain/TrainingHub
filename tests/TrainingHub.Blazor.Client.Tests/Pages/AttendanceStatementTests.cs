using TrainingHub.Blazor.Client.Tests.Infrastructure;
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
    [InlineData("en", "Participation summary", "Absent: 3", "Attendance unknown: 4", "minutes", "On break: 7")]
    [InlineData("fr", "Bilan de participation", "Absences : 3", "Présence inconnue : 4", "minutes", "En pause : 7")]
    [InlineData("ru", "Сводка посещаемости", "Пропуски: 3", "Нет данных о посещении: 4", "минутах", "Перерыв в обучении: 7")]
    public void SummaryIsAvailableWithoutAStatement(string culture, string title, string absent,
        string unknown, string minutes, string onBreak)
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
                    Interrupted = 2,
                    OnBreak = 7
                }
            });

            var page = Render<AttendanceStatement>(parameters => parameters.Add(view => view.EnrollmentId, _id));

            page.Find(".th-participation").TextContent.Should().Contain(title).And.Contain("Workshop");
            page.Find(".th-participation-marks").TextContent.Should().Contain("1").And.Contain("2").And.Contain(absent);
            page.Find(".th-participation-unmarked").TextContent.Should().Contain(unknown).And.Contain("5").And.Contain("6");
            page.Find(".th-participation-on-break").TextContent.Trim().Should().Be(onBreak);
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

    /// <summary>
    /// ENR-57, ATT-35. The classes made up are said beside the absences, which stay as they are, and each
    /// absence listed says what became of its own make-up.
    /// </summary>
    [Theory]
    [InlineData("en", "Absent: 3", "Of these absences, made up: 1", "Make-up: Made up, class of")]
    [InlineData("fr", "Absences : 3", "Dont rattrapées : 1", "Rattrapage : Effectué, séance du")]
    [InlineData("ru", "Пропуски: 3", "Из них отработано: 1", "Отработка: Отработано, занятие")]
    public void ClassesMadeUp_AreReadBesideTheAbsences_WithoutLoweringThem(string culture, string absent, string madeUp, string made)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var (repaired, asked, untouched, present) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
            var host = Start.AddDays(20);
            _client.Setup(client => client.GetEnrollmentByIdAsync(_id)).ReturnsAsync(new EnrollmentHttpResponse
            {
                Participation = new EnrollmentParticipationSummaryHttpResponse { Present = 1, Absent = 3, MadeUp = 1 },
                AttendanceReviews =
                [
                    new AttendanceReceiptHttpResponse { TrainingOccurrenceId = repaired, StartsAt = Start, CurrentMark = "Absent" },
                    new AttendanceReceiptHttpResponse { TrainingOccurrenceId = asked, StartsAt = Start, CurrentMark = "Absent" },
                    new AttendanceReceiptHttpResponse { TrainingOccurrenceId = untouched, StartsAt = Start, CurrentMark = "Absent" },
                    new AttendanceReceiptHttpResponse { TrainingOccurrenceId = present, StartsAt = Start, CurrentMark = "Present" }
                ],
                MakeUps =
                [
                    new MakeUpHttpResponse { MissedOccurrenceId = repaired, Status = "Refused", RequestedAt = Start.AddDays(1) },
                    new MakeUpHttpResponse
                    {
                        MissedOccurrenceId = repaired, Status = "Booked", Attended = true, RequestedAt = Start.AddDays(2),
                        Class = new MakeUpClassHttpResponse { StartsAt = host }
                    },
                    new MakeUpHttpResponse { MissedOccurrenceId = asked, Status = "Requested", RequestedAt = Start.AddDays(2) },
                    new MakeUpHttpResponse { MissedOccurrenceId = present, Status = "Closed", RequestedAt = Start.AddDays(2) }
                ]
            });

            var page = Render<AttendanceStatement>(parameters => parameters.Add(view => view.EnrollmentId, _id));

            page.Find(".th-participation-marks").TextContent.Should().Contain(absent);
            page.Find(".th-participation-made-up").TextContent.Should().Be(madeUp);
            page.Find(".th-participation-make-ups").GetAttribute("href").Should().Be($"/account/enrollments/{_id}");
            var lines = page.FindAll(".th-review-make-up");
            lines.Should().HaveCount(2);
            lines[0].TextContent.Should().Contain(made).And.Contain(SessionTimes.Day(host));
            lines[1].QuerySelector("a")!.GetAttribute("href").Should().Be($"/account/enrollments/{_id}");
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>Without an absence there is nothing to make up, and the summary says nothing about it.</summary>
    [Fact]
    public void WithoutAnAbsence_NothingIsSaidOfAMakeUp()
    {
        _client.Setup(client => client.GetEnrollmentByIdAsync(_id)).ReturnsAsync(
            new EnrollmentHttpResponse { Participation = new EnrollmentParticipationSummaryHttpResponse { Present = 2 } });

        Render<AttendanceStatement>(parameters => parameters.Add(view => view.EnrollmentId, _id))
            .FindAll(".th-participation-made-up, .th-participation-make-ups").Should().BeEmpty();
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

    /// <summary>Submission refreshes the receipt separately from printable evidence.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OwnerCanRequestReviewOrAppeal(bool appeal)
    {
        var day = Guid.CreateVersion7();
        var receipt = new AttendanceReceiptHttpResponse
        {
            TrainingOccurrenceId = day,
            StartsAt = Start,
            CurrentMark = "Absent",
            CanRequest = true,
            RequestedAt = appeal ? Start : null,
            Accepted = appeal ? false : null,
            RequestedMark = appeal ? "Present" : null
        };
        var detail = Issued();
        detail.AttendanceReviews = [receipt];
        _client.Setup(client => client.GetEnrollmentByIdAsync(_id)).ReturnsAsync(detail);
        _client.Setup(client => client.RequestAttendanceReviewAsync(_id, day,
            It.Is<RequestAttendanceReviewHttpRequest>(body => body.Appeal == appeal && body.RequestedMark == "Present")))
            .Callback(() =>
            {
                receipt.RequestedAt = Start.AddDays(1);
                receipt.Appeal = appeal;
                receipt.Accepted = null;
                receipt.RequestedMark = "Present";
                receipt.CanRequest = false;
            }).Returns(Task.CompletedTask);
        var page = Render<AttendanceStatement>(parameters => parameters.Add(view => view.EnrollmentId, _id));
        page.FindAll(".th-propose-Absent").Should().BeEmpty();
        page.Find(".th-propose-Present").Click();
        page.Find(".th-review-send").Click();
        page.WaitForAssertion(() => page.Find(".th-review-receipt").TextContent.Should().Contain("Awaiting review"));
        page.FindAll(".th-propose-Present").Should().BeEmpty();
        page.Find(".th-statement").TextContent.Should().NotContain("Awaiting review");
        _client.Verify(client => client.GetEnrollmentByIdAsync(_id), Times.Exactly(2));
    }

    /// <summary>A request refused after the deadline refreshes the stale action.</summary>
    [Fact]
    public void Review_StaleRequestRefreshesThePage()
    {
        var receipt = new AttendanceReceiptHttpResponse
        {
            TrainingOccurrenceId = Guid.CreateVersion7(),
            StartsAt = Start,
            CurrentMark = "NotRecorded",
            CanRequest = true
        };
        _client.SetupSequence(client => client.GetEnrollmentByIdAsync(_id))
            .ReturnsAsync(new EnrollmentHttpResponse { AttendanceReviews = [receipt] }).ReturnsAsync(Issued());
        _client.Setup(client => client.RequestAttendanceReviewAsync(_id, receipt.TrainingOccurrenceId,
            It.IsAny<RequestAttendanceReviewHttpRequest>())).ThrowsAsync(ApiExceptions.Refused(400, "Review closed."));
        var page = Render<AttendanceStatement>(parameters => parameters.Add(view => view.EnrollmentId, _id));
        page.Find(".th-propose-Present").Click();
        page.Find(".th-review-send").Click();
        page.WaitForAssertion(() => page.Find(".th-review-error").TextContent.Should().Contain("Review closed."));
        page.FindAll(".th-reviews").Should().BeEmpty();
    }

    /// <summary>A final decision and a missing mark each have their own localized status.</summary>
    [Theory]
    [InlineData("en", "Approved.", "Missing mark reported")]
    [InlineData("fr", "Demande acceptée.", "Absence de pointage signalée")]
    [InlineData("ru", "Одобрено.", "Отсутствие отметки передано")]
    public void Review_ReceiptsArePrivateAndLocalized(string culture, string approved, string escalated)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var detail = Issued();
            detail.AttendanceReviews =
            [
                new AttendanceReceiptHttpResponse
                {
                    StartsAt = Start,
                    RequestedAt = Start,
                    CurrentMark = "Present",
                    RequestedMark = "Present",
                    Accepted = true,
                    ReviewedAt = Start.AddDays(1)
                },
                new AttendanceReceiptHttpResponse
                {
                    StartsAt = Start.AddDays(2),
                    RequestedAt = Start.AddDays(2),
                    CurrentMark = "NotRecorded",
                    RequestedMark = "Late"
                }
            ];
            _client.Setup(client => client.GetEnrollmentByIdAsync(_id)).ReturnsAsync(detail);
            var page = Render<AttendanceStatement>(parameters => parameters.Add(view => view.EnrollmentId, _id));
            page.Find(".th-reviews").TextContent.Should().Contain(approved).And.Contain(escalated);
            page.Find(".th-statement").TextContent.Should().NotContain(approved).And.NotContain(escalated);
            page.FindAll(".th-propose-Present").Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>A verified zero prints beside its own class. Missing minutes remain blank.</summary>
    [Fact]
    public void VerifiedZeroIsDistinctFromMissingTimes()
    {
        var detail = Issued();
        detail.Statement!.Occurrences[0].AttendedMinutes = 0;
        detail.Participation = new EnrollmentParticipationSummaryHttpResponse { AttendedMinutes = 0 };
        _client.Setup(client => client.GetEnrollmentByIdAsync(_id)).ReturnsAsync(detail);

        var page = Render<AttendanceStatement>(parameters => parameters.Add(view => view.EnrollmentId, _id));

        page.FindAll(".th-statement-minutes").Single().TextContent.Should().Contain("0");
        page.Find(".th-participation-minutes").TextContent.Should().Contain("0");
    }
}
