using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using MudBlazor.Extensions;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>Trainer-only evaluations of each day's attendees, including the seven-day cutoff.</summary>
public sealed class SessionEvaluationsTests : ComponentTest
{
    private readonly TrainingSessionHttpResponse _session = TrainingSessionSamples.Published(Guid.CreateVersion7());
    private readonly Mock<IAttendanceClient> _attendance = new();

    /// <summary>Use the generated attendance client for reads and submissions.</summary>
    public SessionEvaluationsTests() => Services.AddSingleton(_attendance.Object);

    /// <summary>A pending read shows progress, then explains which attendees can be evaluated.</summary>
    [Fact]
    public void NoAttendance_ExplainsWhoAppearsAfterLoading()
    {
        var pending = new TaskCompletionSource<SessionEvaluationsHttpResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        _attendance.Setup(client => client.GetSessionEvaluationsAsync(_session.Id)).Returns(pending.Task);

        var view = Register();
        view.FindAll(".th-evaluations-loading").Should().ContainSingle();
        pending.SetResult(new SessionEvaluationsHttpResponse { Entries = [] });

        view.WaitForAssertion(() => view.Find(".th-evaluations-empty").TextContent.Should().Contain("present or late"));
    }

    /// <summary>A read failure can be retried from the tab.</summary>
    [Fact]
    public void RetryAfterAnOutage_LoadsTheAttendees()
    {
        _attendance.SetupSequence(client => client.GetSessionEvaluationsAsync(_session.Id))
            .ThrowsAsync(new HttpRequestException("offline"))
            .ReturnsAsync(With(Attendee()));

        var view = Register();
        view.Find(".th-evaluations-retry").Click();

        view.WaitForAssertion(() => view.Find(".th-evaluation-name").TextContent.Should().Be("Ada Lovelace"));
        view.Find(".th-evaluation-missing").TextContent.Should().Be("Grade required");
        view.Find(".th-evaluation-deadline").TextContent.Should().Contain("Brussels");
    }

    /// <summary>Closing the window never changes missing grades into zeroes.</summary>
    [Fact]
    public void AnExpiredMissingGradeIsExcluded()
    {
        var entry = Attendee();
        entry.CanEvaluate = false;
        entry.Firstname = entry.Lastname = null;
        Read(entry);

        var view = Register();

        view.Find(".th-evaluation-name").TextContent.Should().Be("A member");
        view.Find(".th-evaluation-missing").TextContent.Should().Contain("Excluded");
        view.Find(".th-evaluation-average").TextContent.Should().Contain("No session average");
        view.FindAll(".th-evaluation-edit").Should().BeEmpty();
        view.FindAll(".th-evaluation-deadline").Should().BeEmpty();
    }

    /// <summary>Suspension prevents a write even before the deadline.</summary>
    [Fact]
    public void SuspensionKeepsTheReadOnly()
    {
        var entry = Attendee(8);
        entry.IsNegative = true;
        entry.Motives = ["DisturbsOthers"];
        entry.Comment = "Talked through the lecture.";
        Read(entry);

        var view = Register(suspended: true);

        view.Find(".th-evaluation-status").TextContent.Should().Be("Provisional");
        view.Find(".th-evaluation-explanation").TextContent.Should().Be("Talked through the lecture.");
        view.Find(".th-evaluation-conduct").TextContent.Should().Be("Disrupts others");
        view.FindAll(".th-evaluation-negative").Should().ContainSingle();
        view.FindAll(".th-evaluation-edit").Should().BeEmpty();
    }

    /// <summary>Zero is a grade. The read after a write supplies the new mean and its denominator.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task ALowGradeRequiresAnExplanationAndRefreshesTheAverage(int score)
    {
        var entry = Attendee();
        var revised = Attendee(score);
        revised.EnrollmentId = entry.EnrollmentId;
        revised.Average = (score + 8) / 2.0;
        revised.GradeCount = 2;
        _attendance.SetupSequence(client => client.GetSessionEvaluationsAsync(_session.Id))
            .ReturnsAsync(With(entry))
            .ReturnsAsync(With(revised));

        var view = Register();
        view.Find(".th-evaluation-edit").Click();
        view.Find(".th-evaluation-save").HasAttribute("disabled").Should().BeTrue();
        await view.InvokeAsync(() => view.FindComponent<MudSelect<int?>>().Instance.ValueChanged.InvokeAsync(score));
        view.Find(".th-evaluation-save").HasAttribute("disabled").Should().BeTrue();
        await view.InvokeAsync(() => view.FindComponent<MudTextField<string>>().Instance.ValueChanged.InvokeAsync("Review the examples."));
        view.Find(".th-evaluation-save").Click();

        view.WaitForAssertion(() => view.Find(".th-evaluation-average").TextContent.Should()
            .Contain($"{revised.Average:F2}/10").And.Contain("Grades recorded: 2"));
        view.Find(".th-evaluation-score").TextContent.Should().Be($"{score}/10");
        _attendance.Verify(client => client.EvaluateParticipantAsync(_session.Id, entry.TrainingOccurrenceId,
            entry.EnrollmentId, It.Is<EvaluateParticipantHttpRequest>(body =>
                body.Score == score && body.Comment == "Review the examples." && body.Motives.Count == 0)), Times.Once);
    }

    /// <summary>A score of six needs no explanation unless the trainer selects Other.</summary>
    /// <remarks>
    /// Each press is awaited. A press made while the renderer is busy is handled later, and a test
    /// that reads the screen at once reads it as it was before the press (#505).
    /// </remarks>
    [Fact]
    public async Task OtherRequiresAnExplanation_AndCancelLeavesTheGradeUntouched()
    {
        Read(Attendee(6));
        var view = Register();
        await PressAsync(view, ".th-evaluation-edit");
        view.Find(".th-evaluation-save").HasAttribute("disabled").Should().BeFalse();

        var other = view.FindComponents<MudCheckBox<bool>>().Single(box => box.Instance.Label == "Other");
        await view.InvokeAsync(() => other.Instance.ValueChanged.InvokeAsync(true));
        view.Find(".th-evaluation-save").HasAttribute("disabled").Should().BeTrue();
        await view.InvokeAsync(() => other.Instance.ValueChanged.InvokeAsync(false));
        view.Find(".th-evaluation-save").HasAttribute("disabled").Should().BeFalse();
        await PressAsync(view, ".th-evaluation-cancel");

        view.FindAll(".th-evaluation-save").Should().BeEmpty();
        view.Find(".th-evaluation-score").TextContent.Should().Be("6/10");
        _attendance.Verify(client => client.EvaluateParticipantAsync(It.IsAny<Guid>(), It.IsAny<Guid>(),
            It.IsAny<Guid>(), It.IsAny<EvaluateParticipantHttpRequest>()), Times.Never);
    }

    /// <summary>The server has the final say when an editor stays open past the cutoff.</summary>
    [Fact]
    public void AStaleEvaluationReloadsTheClosedWindow()
    {
        var entry = Attendee(7);
        var final = Attendee(7);
        final.EnrollmentId = entry.EnrollmentId;
        final.CanEvaluate = final.IsProvisional = false;
        _attendance.SetupSequence(client => client.GetSessionEvaluationsAsync(_session.Id))
            .ReturnsAsync(With(entry))
            .ReturnsAsync(With(final));
        _attendance.Setup(client => client.EvaluateParticipantAsync(_session.Id, entry.TrainingOccurrenceId,
                entry.EnrollmentId, It.IsAny<EvaluateParticipantHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, "The evaluation window is closed."));

        var view = Register();
        view.Find(".th-evaluation-edit").Click();
        view.Find(".th-evaluation-save").Click();

        view.WaitForAssertion(() => view.Find(".th-evaluation-refused").TextContent.Should().Contain("The evaluation window is closed."));
        view.Find(".th-evaluation-status").TextContent.Should().Be("Final");
        view.FindAll(".th-evaluation-edit").Should().BeEmpty();
    }

    /// <summary>A transport error leaves the editor and its inputs available for a retry.</summary>
    [Fact]
    public void AFailedSubmissionKeepsTheEditor()
    {
        var entry = Attendee(9);
        Read(entry);
        _attendance.Setup(client => client.EvaluateParticipantAsync(_session.Id, entry.TrainingOccurrenceId,
                entry.EnrollmentId, It.IsAny<EvaluateParticipantHttpRequest>()))
            .ThrowsAsync(new HttpRequestException("offline"));

        var view = Register();
        view.Find(".th-evaluation-edit").Click();
        view.Find(".th-evaluation-save").Click();

        view.WaitForAssertion(() => view.Find(".th-evaluation-refused").TextContent.Should().Contain("could not be saved"));
        view.FindComponent<MudSelect<int?>>().Instance.GetState(x => x.Value).Should().Be(9);
    }

    private IRenderedComponent<SessionEvaluations> Register(bool suspended = false) =>
        Render<SessionEvaluations>(parameters => parameters
            .Add(view => view.Session, _session)
            .Add(view => view.Suspended, suspended));

    private static Task PressAsync(IRenderedComponent<SessionEvaluations> view, string selector) =>
        view.InvokeAsync(() => view.Find(selector).ClickAsync(new MouseEventArgs()));

    private void Read(ParticipantEvaluationHttpResponse entry) =>
        _attendance.Setup(client => client.GetSessionEvaluationsAsync(_session.Id)).ReturnsAsync(With(entry));

    private static SessionEvaluationsHttpResponse With(ParticipantEvaluationHttpResponse entry) => new() { Entries = [entry] };

    private ParticipantEvaluationHttpResponse Attendee(int? score = null) => new()
    {
        TrainingOccurrenceId = _session.Occurrences[0].Id,
        StartsAt = _session.Occurrences[0].StartsAt,
        Deadline = _session.Occurrences[0].EndsAt.AddDays(7),
        EnrollmentId = Guid.CreateVersion7(),
        Firstname = "Ada",
        Lastname = "Lovelace",
        Score = score,
        CanEvaluate = true,
        IsProvisional = score.HasValue,
        Average = score,
        GradeCount = score.HasValue ? 1 : 0
    };
}
