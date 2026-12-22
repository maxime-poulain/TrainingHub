using MudBlazor;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TrainingHub.Blazor.Client.Components.Administration;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Administration;

/// <summary>Review the exact request, including the missing mark path.</summary>
public sealed class AttendanceReviewsTests : ComponentTest
{
    private readonly Mock<IAttendanceAdministrationClient> _client = new();

    /// <summary>Provide the administration client.</summary>
    public AttendanceReviewsTests() => Services.AddSingleton(_client.Object);

    /// <summary>A missing mark is escalated. Approval of a correction requires a reason.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Review_DecidesOnlyTheDisplayedRequest(bool missing)
    {
        var row = new PendingReviewHttpResponse
        {
            EnrollmentId = Guid.CreateVersion7(),
            TrainingOccurrenceId = Guid.CreateVersion7(),
            CanApprove = !missing,
            MarkRevision = 2,
            OriginalMark = "NotRecorded",
            CurrentMark = missing ? "NotRecorded" : "Absent",
            RequestedMark = "Present",
            StartsAt = DateTimeOffset.UtcNow,
            RequestedAt = DateTimeOffset.UtcNow
        };
        _client.SetupSequence(client => client.GetPendingReviewsAsync(1, 10))
            .ReturnsAsync(new PagedHttpResponseOfPendingReviewHttpResponse { Items = [row] })
            .ReturnsAsync(new PagedHttpResponseOfPendingReviewHttpResponse { Items = [] });
        var page = Render<AttendanceReviews>();
        page.Find(".th-review-load").Click();
        if (missing)
        {
            page.FindAll(".th-review-approve").Should().BeEmpty();
            page.FindAll(".th-review-escalated").Should().ContainSingle();
            page.Find(".th-review-reject").Click();
        }
        else
        {
            page.Find(".th-review-approve").HasAttribute("disabled").Should().BeTrue();
            page.Find(".th-review-item textarea").Input("Signed register");
            page.Find(".th-review-approve").Click();
        }

        page.WaitForAssertion(() => page.FindAll(".th-review-empty").Should().ContainSingle());
        _client.Verify(client => client.DecideAttendanceReviewAsync(row.EnrollmentId, row.TrainingOccurrenceId,
            It.Is<DecideAttendanceReviewHttpRequest>(body => body.RequestedAt == row.RequestedAt
                && body.ExpectedMarkRevision == 2 && body.ExpectedMark == row.CurrentMark && body.Accepted == !missing
                && body.Reason == (missing ? null : "Signed register"))), Times.Once);
    }

    /// <summary>Once only administration can supply a missing mark, the queue says so and asks for the reason.</summary>
    [Fact]
    public void Review_MissingMarkAfterTheRecordingWindow_IsRecordedWithAReason()
    {
        var row = new PendingReviewHttpResponse
        {
            EnrollmentId = Guid.CreateVersion7(),
            TrainingOccurrenceId = Guid.CreateVersion7(),
            CanApprove = true,
            OriginalMark = "NotRecorded",
            CurrentMark = "NotRecorded",
            RequestedMark = "Present",
            StartsAt = DateTimeOffset.UtcNow,
            RequestedAt = DateTimeOffset.UtcNow
        };
        _client.Setup(client => client.GetPendingReviewsAsync(1, 10))
            .ReturnsAsync(new PagedHttpResponseOfPendingReviewHttpResponse { Items = [row] });
        var page = Render<AttendanceReviews>();
        page.Find(".th-review-load").Click();

        page.FindAll(".th-review-escalated").Should().BeEmpty();
        page.Find(".th-review-first-mark").TextContent.Should().Contain("The trainer can no longer record this mark.");
        page.Find(".th-review-approve").HasAttribute("disabled").Should().BeTrue();
        page.Find(".th-review-item textarea").Input("Signed register");
        page.Find(".th-review-approve").Click();

        _client.Verify(client => client.DecideAttendanceReviewAsync(row.EnrollmentId, row.TrainingOccurrenceId,
            It.Is<DecideAttendanceReviewHttpRequest>(body => body.Accepted && body.ExpectedMark == "NotRecorded"
                && body.Reason == "Signed register")), Times.Once);
    }

    /// <summary>Allow another attempt when the queue is unavailable.</summary>
    [Fact]
    public void Review_QueueUnavailableShowsAnError()
    {
        _client.Setup(client => client.GetPendingReviewsAsync(1, 10)).ThrowsAsync(new HttpRequestException());
        var page = Render<AttendanceReviews>();
        page.Find(".th-review-load").Click();
        page.WaitForAssertion(() => page.FindAll(".th-review-error").Should().ContainSingle());
        page.Find(".th-review-load").HasAttribute("disabled").Should().BeFalse();
    }

    /// <summary>A stale decision on the second page clears the old mark and allows a fresh read.</summary>
    [Fact]
    public async Task Review_StaleDecisionHidesOutdatedEvidence()
    {
        var waiting = new TaskCompletionSource<PagedHttpResponseOfPendingReviewHttpResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var row = new PendingReviewHttpResponse
        {
            TrainingOccurrenceId = Guid.CreateVersion7(),
            EnrollmentId = Guid.CreateVersion7(),
            StartsAt = DateTimeOffset.UtcNow,
            RequestedAt = DateTimeOffset.UtcNow,
            OriginalMark = "Absent",
            CurrentMark = "Present",
            RequestedMark = "Present",
            CanApprove = true,
            Appeal = true
        };
        _client.Setup(client => client.GetPendingReviewsAsync(1, 10)).Returns(waiting.Task);
        _client.Setup(client => client.GetPendingReviewsAsync(2, 10))
            .ReturnsAsync(new PagedHttpResponseOfPendingReviewHttpResponse { Items = [row], Page = 2, TotalPages = 2 });
        _client.Setup(client => client.DecideAttendanceReviewAsync(row.EnrollmentId, row.TrainingOccurrenceId,
            It.IsAny<DecideAttendanceReviewHttpRequest>())).ThrowsAsync(ApiExceptions.Refused(409, "Mark changed."));
        var page = Render<AttendanceReviews>();
        page.Find(".th-review-load").Click();
        page.FindAll(".th-review-loading").Should().ContainSingle();
        waiting.SetResult(new PagedHttpResponseOfPendingReviewHttpResponse { Items = [row], Page = 1, TotalPages = 2 });
        page.WaitForAssertion(() => page.FindAll(".th-review-item").Should().ContainSingle());
        await page.InvokeAsync(() => page.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));
        page.Find(".th-review-approve").Click();
        page.WaitForAssertion(() => page.Find(".th-review-error").TextContent.Should().Contain("The request or mark changed."));
        page.FindAll(".th-review-item").Should().BeEmpty();
        _client.Verify(client => client.GetPendingReviewsAsync(2, 10), Times.Once);
    }
}
