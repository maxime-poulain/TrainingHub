using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.Blazor.Client.Pages.Administration;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>Trainers read declarations. Administration alone decides requests.</summary>
public sealed class AbsenceReportsTests : ComponentTest
{
    private readonly Mock<IAttendanceAdministrationClient> _admin = new();
    private readonly AbsenceReportHttpResponse _report = new()
    {
        TrainingSessionId = Guid.CreateVersion7(),
        TrainingOccurrenceId = Guid.CreateVersion7(),
        EnrollmentId = Guid.CreateVersion7(),
        Firstname = "Ada",
        Lastname = "Lovelace",
        AbsenceStatus = "Pending",
        CanReview = true,
        StartsAt = TrainingSessionSamples.StartsAt,
        EndsAt = TrainingSessionSamples.StartsAt.AddHours(2),
        ReportedAt = TrainingSessionSamples.StartsAt.AddDays(-1)
    };

    /// <summary>The administration page uses the generated administration client.</summary>
    public AbsenceReportsTests() => Services.AddSingleton(_admin.Object);

    /// <summary>The timestamp guards against a later declaration on the same enrollment.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ADecision_ConcernsTheDisplayedRequest(bool accepted)
    {
        _admin.SetupSequence(client => client.GetPendingAbsencesAsync(1, 10))
            .ReturnsAsync(Pending()).ReturnsAsync(Empty());

        var page = OpenReports();

        page.Find(".th-absence-participant").TextContent.Trim().Should().Be("Ada Lovelace");
        page.Find(accepted ? ".th-absence-accept" : ".th-absence-reject").Click();
        page.WaitForAssertion(() => page.FindAll(".th-absences-empty").Should().ContainSingle());
        page.FindAll(".th-absence-saved").Should().ContainSingle();
        _admin.Verify(client => client.ReviewAbsenceAsync(
            _report.TrainingSessionId, _report.TrainingOccurrenceId, _report.EnrollmentId,
            It.Is<ReviewAbsenceHttpRequest>(body => body.Accepted == accepted && body.ReportedAt == _report.ReportedAt)),
            Times.Once);
        _admin.Verify(client => client.GetPendingAbsencesAsync(1, 10), Times.Exactly(2));
        _admin.VerifyNoOtherCalls();
    }

    /// <summary>Planning exposes neither a review action nor the outcome, even with an overbroad response.</summary>
    [Fact]
    public async Task Trainers_SeeOnlyTheDeclarationForTheirAssignedDay()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        var assigned = session.Occurrences[0];
        session.Occurrences[1].AssignedToOwner = false;
        var attendance = new Mock<IAttendanceClient>();
        var first = Pending();
        first.TotalPages = 2;
        var second = new PagedHttpResponseOfAbsenceReportHttpResponse
        {
            Page = 2,
            TotalPages = 2,
            Items = [new AbsenceReportHttpResponse { Firstname = "Grace", Lastname = "Hopper" }]
        };
        attendance.Setup(client => client.GetAbsenceReportsAsync(session.Id, assigned.Id, 1, 10)).ReturnsAsync(first);
        attendance.Setup(client => client.GetAbsenceReportsAsync(session.Id, assigned.Id, 2, 10)).ReturnsAsync(second);
        Services.AddSingleton(attendance.Object);
        Services.AddSingleton(Mock.Of<ITrainingSessionClient>());

        var planning = Render<SessionPlanning>(parameters => parameters.Add(view => view.Session, session));
        planning.FindAll(".th-absences-toggle").Should().ContainSingle();
        planning.Find(".th-absences-toggle").Click();

        planning.Find(".th-absence-participant").TextContent.Trim().Should().Be("Ada Lovelace");
        planning.FindAll(".th-absence-accept, .th-absence-reject, .th-absence-status").Should().BeEmpty();
        await planning.InvokeAsync(() => planning.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));
        planning.Find(".th-absence-participant").TextContent.Trim().Should().Be("Grace Hopper");
        attendance.Verify(client => client.GetAbsenceReportsAsync(session.Id, assigned.Id, 2, 10), Times.Once);
        _admin.VerifyNoOtherCalls();
    }

    /// <summary>Reload a refused request in place, keeping the refusal visible.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AFailedDecision_ReloadsReports(bool stale)
    {
        _admin.SetupSequence(client => client.GetPendingAbsencesAsync(1, 10))
            .ReturnsAsync(Pending()).ReturnsAsync(Empty());
        _admin.Setup(client => client.ReviewAbsenceAsync(
                _report.TrainingSessionId, _report.TrainingOccurrenceId, _report.EnrollmentId,
                It.IsAny<ReviewAbsenceHttpRequest>()))
            .ThrowsAsync(stale ? ApiExceptions.RefusedWithDomainErrors(409, "Already withdrawn.") : ApiExceptions.Unreachable());

        var page = OpenReports();
        page.Find(".th-absence-accept").Click();

        page.WaitForAssertion(() => page.FindAll(".th-absences-empty").Should().ContainSingle());
        page.Find(".th-absences-error").TextContent.Should().Contain(
            stale ? "Already withdrawn." : "Could not save your decision.");
        page.FindAll(".th-absence-report").Should().BeEmpty();
    }

    /// <summary>Moving off the final page returns to the last remaining page.</summary>
    [Fact]
    public async Task TheLastRequestOnPageTwo_ReturnsToPageOne()
    {
        var first = Pending();
        first.TotalPages = 2;
        var second = Pending();
        second.Page = 2;
        second.TotalPages = 2;
        _admin.SetupSequence(client => client.GetPendingAbsencesAsync(1, 10))
            .ReturnsAsync(first).ReturnsAsync(Pending());
        _admin.SetupSequence(client => client.GetPendingAbsencesAsync(2, 10))
            .ReturnsAsync(second).ReturnsAsync(Empty());

        var page = OpenReports();
        await page.InvokeAsync(() => page.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));
        page.Find(".th-absence-accept").Click();

        page.WaitForAssertion(() => page.FindAll(".th-absences-pages").Should().BeEmpty());
        page.FindAll(".th-absence-report").Should().ContainSingle();
        _admin.Verify(client => client.GetPendingAbsencesAsync(1, 10), Times.Exactly(2));
    }

    /// <summary>Loading, failure and retry do not leak an earlier list of participants.</summary>
    [Fact]
    public void AFailedRead_AllowsRetryAndReopening()
    {
        var pending = new TaskCompletionSource<PagedHttpResponseOfAbsenceReportHttpResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _report.Firstname = null;
        _report.Lastname = null;
        _report.CanReview = false;
        _admin.SetupSequence(client => client.GetPendingAbsencesAsync(1, 10))
            .Returns(pending.Task).ReturnsAsync(Empty()).ReturnsAsync(Pending());

        var page = OpenReports();
        page.FindAll(".th-absences-loading").Should().ContainSingle();
        pending.SetException(ApiExceptions.Unreachable());
        page.WaitForAssertion(() => page.FindAll(".th-absences-error").Should().ContainSingle());
        page.Find(".th-absences-retry").Click();

        page.WaitForAssertion(() => page.FindAll(".th-absences-empty").Should().ContainSingle());
        page.FindAll(".th-absences-error").Should().BeEmpty();
        page.Find(".th-absences-toggle").Click();
        page.WaitForAssertion(() => page.FindAll(".th-absences-empty").Should().BeEmpty());
        page.Find(".th-absences-toggle").Click();
        page.WaitForAssertion(() => page.FindAll(".th-absence-report").Should().ContainSingle());
        page.Find(".th-absence-participant").TextContent.Trim().Should().NotBeEmpty();
        page.FindAll(".th-absence-accept, .th-absence-reject").Should().BeEmpty();
    }

    private IRenderedComponent<AttendanceAdministration> OpenReports()
    {
        var page = Render<AttendanceAdministration>();
        _admin.VerifyNoOtherCalls();
        page.Find(".th-absences-toggle").Click();
        return page;
    }

    private PagedHttpResponseOfAbsenceReportHttpResponse Pending() =>
        new() { Items = [_report], Page = 1, TotalPages = 1 };

    private static PagedHttpResponseOfAbsenceReportHttpResponse Empty() =>
        new() { Items = [], Page = 1, TotalPages = 1 };
}
