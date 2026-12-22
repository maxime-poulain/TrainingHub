using System.Globalization;
using System.Text.Json;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>
/// The breaks participants take, as their trainer reads and answers them on the roster (ADR 0199).
/// </summary>
public sealed class SessionParticipantBreaksTests : ComponentTest
{
    private static readonly Guid SessionId = Guid.CreateVersion7();

    private readonly Mock<ITrainingSessionClient> _sessions = new();
    private readonly TrainingOccurrenceHttpResponse[] _classes = [.. Enumerable.Range(0, 4).Select(week =>
    {
        var start = DateTimeOffset.UtcNow.AddDays(3 + (7 * week));
        return new TrainingOccurrenceHttpResponse { Id = Guid.CreateVersion7(), StartsAt = start, EndsAt = start.AddHours(3) };
    })];

    /// <summary>Registers the session client.</summary>
    public SessionParticipantBreaksTests()
    {
        Services.AddSingleton(_sessions.Object);
        Services.AddSingleton(Mock.Of<IEnrollmentAdministrationClient>());
    }

    /// <summary>ENR-68. A request reads by name, with every class and the return, in the trainer's language.</summary>
    [Theory]
    [InlineData("en", "Break requested by Ada Lovelace", "Approve the break", "Refuse the break")]
    [InlineData("fr", "Pause demandée par Ada Lovelace", "Accepter la pause", "Refuser la pause")]
    [InlineData("ru", "Запрос о перерыве в обучении: Ada Lovelace", "Одобрить перерыв", "Отказать в перерыве")]
    public void ARequest_ReadsWithItsDates(string culture, string heading, string approve, string refuse)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            Answering(Asking());

            var roster = Roster();

            roster.Find(".th-break-request-name").TextContent.Trim().Should().Be(heading);
            roster.FindAll(".th-break-classes li").Select(line => line.TextContent).Should().SatisfyRespectively(
                line => line.Should().Contain(SessionTimes.Day(_classes[1].StartsAt)),
                line => line.Should().Contain(SessionTimes.Day(_classes[2].StartsAt)));
            roster.Find(".th-break-return").TextContent.Should().Contain(SessionTimes.Day(_classes[3].StartsAt));
            roster.Find(".th-break-approve").TextContent.Trim().Should().Be(approve);
            roster.Find(".th-break-refuse").TextContent.Trim().Should().Be(refuse);
            roster.FindAll(".th-participant-day-break, .th-participant-back, .th-break-stale").Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>The answer names the request that was read, and the roster read again shows the classes missed.</summary>
    [Theory]
    [InlineData(true, "You approved the break of Ada Lovelace.")]
    [InlineData(false, "You refused the break of Ada Lovelace.")]
    public async Task Answering_SendsTheRequestRead_AndRefreshesTheRoster(bool approved, string message)
    {
        var before = Asking();
        var after = Asking(approved ? "Approved" : "Refused");
        if (approved)
        {
            after.OnBreakOccurrences = [_classes[2].Id, _classes[1].Id, Guid.CreateVersion7()];
            after.ParticipationBreak!.ResumesAt = _classes[3].StartsAt;
        }

        Answering(before, after);
        var changed = 0;
        var roster = Roster(changed: () => changed++);

        await AnswerAsync(roster, approved, confirm: true);

        roster.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(message));
        roster.WaitForAssertion(() => roster.FindAll(".th-break-request").Should().BeEmpty());
        roster.FindAll(".th-participant-day-break").Select(line => line.TextContent.Trim()).Should().Equal(approved
            ? [.. _classes[1..3].Select(day => $"On break for the class of {SessionTimes.Day(day.StartsAt)} at {SessionTimes.Time(day.StartsAt)}")]
            : []);
        roster.FindAll(".th-participant-back").Should().HaveCount(approved ? 1 : 0);
        changed.Should().Be(1);
        _sessions.Verify(client => client.DecideParticipationBreakAsync(SessionId, before.EnrollmentId,
            It.Is<DecideParticipationBreakHttpRequest>(answer => answer.Approved == approved
                && answer.RequestedAt == before.ParticipationBreak!.RequestedAt)), Times.Once);
    }

    /// <summary>Canceling the confirmation of either answer sends nothing.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelingTheAnswer_SendsNothing(bool approved)
    {
        Answering(Asking());
        var roster = Roster();

        await AnswerAsync(roster, approved, confirm: false);

        roster.WaitForAssertion(() => roster.Find(".th-break-refuse").HasAttribute("disabled").Should().BeFalse());
        _sessions.Verify(client => client.DecideParticipationBreakAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DecideParticipationBreakHttpRequest>()), Times.Never);
        _sessions.Verify(client => client.GetTrainingSessionParticipantsAsync(SessionId, 1, 20), Times.Once);
    }

    /// <summary>An answer that did not pass explains why over the roster read again, and is never sent twice.</summary>
    [Theory]
    [InlineData(409, "Enrollment.BreakChanged", "The classes changed since this break was requested.")]
    [InlineData(400, "TrainingSession.OccurrenceStarted", "A class of this break has started. The request can only be refused now.")]
    [InlineData(503, "", "We could not confirm your answer. Check the request before trying again.")]
    public async Task AStaleAnswer_Explains_AndRefreshesTheRoster(int status, string code, string message)
    {
        var before = Asking();
        Answering(before, Asking("Lapsed"));
        _sessions.Setup(client => client.DecideParticipationBreakAsync(SessionId, before.EnrollmentId, It.IsAny<DecideParticipationBreakHttpRequest>()))
            .ThrowsAsync(status == 503 ? ApiExceptions.Unreachable() : Refusal(status, code, "The classes changed since this break was requested."));
        var roster = Roster();

        await AnswerAsync(roster, approved: true, confirm: true);

        roster.WaitForAssertion(() => roster.Find(".th-refusal-failed").TextContent.Should().Contain(message));
        roster.WaitForAssertion(() => roster.Find(".th-break-standing").TextContent.Should().Contain("It can only be refused now."));
        roster.FindAll(".th-break-approve").Should().BeEmpty();
        roster.FindAll(".th-break-refuse").Should().ContainSingle();
        Shown().Should().BeEmpty();
        _sessions.Verify(client => client.DecideParticipationBreakAsync(
            SessionId, before.EnrollmentId, It.IsAny<DecideParticipationBreakHttpRequest>()), Times.Once);
    }

    /// <summary>ENR-68. Around the first class missed, the approval leaves and the refusal stays.</summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(-1, false)]
    public void TheApproval_LeavesWithTheFirstClassMissed(int minutes, bool approvable)
    {
        _classes[1].StartsAt = DateTimeOffset.UtcNow.AddMinutes(minutes);
        Answering(Asking());

        var roster = Roster();

        roster.FindAll(".th-break-approve").Should().HaveCount(approvable ? 1 : 0);
        roster.FindAll(".th-break-refuse").Should().ContainSingle();
    }

    /// <summary>A class moved since the request leaves the refusal alone, and says what to ask of the participant.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClassChangedSinceTheRequest_LeavesTheRefusalAlone(bool postponed)
    {
        Answering(Asking());
        _classes[2].Postponed = postponed;
        _classes[2].StartsAt = _classes[2].StartsAt.AddHours(postponed ? 0 : 1);

        var roster = Roster();

        roster.Find(".th-break-stale").TextContent.Should().Contain("ask the participant for a new one");
        roster.FindAll(".th-break-approve").Should().BeEmpty();
        roster.FindAll(".th-break-refuse").Should().ContainSingle();
    }

    /// <summary>A stand-in, a suspended trainer and a page that knows no dates still read the request.</summary>
    [Theory]
    [InlineData(false, false, true, 0)]
    [InlineData(true, true, true, 0)]
    [InlineData(true, false, false, 2)]
    public void WhoMayNotAnswer_ReadsTheRequestAlone(bool canDecide, bool readOnly, bool knowsDates, int actions)
    {
        var asking = Asking();
        asking.CanDecideBreak = canDecide;
        Answering(asking);

        var roster = Roster(readOnly, knowsDates: knowsDates);

        roster.FindAll(".th-break-classes li").Should().HaveCount(2);
        roster.FindAll(".th-break-approve, .th-break-refuse").Should().HaveCount(actions);
        roster.FindAll(".th-break-stale").Should().BeEmpty();
    }

    /// <summary>An answer on its way belongs to its own session: its late reply names nobody on the next roster.</summary>
    [Fact]
    public async Task LeavingTheRosterWhileAnswering_SuppressesTheOldConfirmation()
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var asking = Asking();
        Answering(asking);
        _sessions.Setup(client => client.DecideParticipationBreakAsync(SessionId, asking.EnrollmentId, It.IsAny<DecideParticipationBreakHttpRequest>()))
            .Returns(pending.Task);
        var next = Guid.CreateVersion7();
        _sessions.Setup(client => client.GetTrainingSessionParticipantsAsync(next, 1, 20)).ReturnsAsync(APage());
        var changed = 0;
        var roster = Roster(changed: () => changed++);
        await AnswerAsync(roster, approved: true, confirm: true);
        roster.WaitForAssertion(() => roster.Find(".th-break-approve").HasAttribute("disabled").Should().BeTrue());

        roster.Render(parameters => parameters.Add(view => view.TrainingSessionId, next));
        roster.WaitForAssertion(() => roster.FindAll(".th-participants-empty").Should().ContainSingle());
        var renderCount = roster.RenderCount;
        await roster.InvokeAsync(pending.SetResult);
        roster.WaitForState(() => roster.RenderCount > renderCount);

        Shown().Should().BeEmpty();
        changed.Should().Be(0);
    }

    private async Task AnswerAsync(IRenderedComponent<SessionParticipants> roster, bool approved, bool confirm)
    {
        var dialog = Render<MudDialogProvider>();
        await roster.InvokeAsync(() => roster.Find(approved ? ".th-break-approve" : ".th-break-refuse").Click());
        dialog.WaitForAssertion(() => dialog.Markup.Should().Contain("Your answer is final")
            .And.Contain(approved ? "Approve the break of Ada Lovelace?" : "Refuse the break of Ada Lovelace?"));
        var action = confirm ? approved ? "Approve the break" : "Refuse the break" : "Cancel";
        dialog.FindAll("button").Last(button => button.TextContent.Trim() == action).Click();
    }

    private IRenderedComponent<SessionParticipants> Roster(bool readOnly = false, Action? changed = null, bool knowsDates = true)
    {
        var roster = Render<SessionParticipants>(parameters => parameters
            .Add(view => view.TrainingSessionId, SessionId)
            .Add(view => view.Occurrences, knowsDates ? _classes : [])
            .Add(view => view.ReadOnly, readOnly)
            .Add(view => view.Changed, () => changed?.Invoke()));
        roster.WaitForAssertion(() => roster.FindAll(".th-participants").Should().ContainSingle());
        return roster;
    }

    // The first answer, then the second for every later read.
    private void Answering(SessionParticipantHttpResponse first, SessionParticipantHttpResponse? then = null)
    {
        var reads = 0;
        _sessions.Setup(client => client.GetTrainingSessionParticipantsAsync(SessionId, 1, It.IsAny<int?>()))
            .ReturnsAsync(() => APage(reads++ == 0 ? first : then ?? first));
    }

    private static PagedHttpResponseOfSessionParticipantHttpResponse APage(params SessionParticipantHttpResponse[] items) =>
        new() { Items = [.. items], Page = 1, PageSize = 20, TotalCount = items.Length, TotalPages = 1 };

    // Ada asked to miss the second and third classes, and to come back for the fourth.
    private SessionParticipantHttpResponse Asking(string status = "Requested") => new()
    {
        EnrollmentId = Guid.CreateVersion7(),
        Firstname = "Ada",
        Lastname = "Lovelace",
        Seat = "Onsite",
        EnrolledAt = DateTimeOffset.UtcNow.AddDays(-10),
        CanDecideBreak = true,
        ParticipationBreak = new ParticipationBreakHttpResponse
        {
            BreakStatus = status,
            RequestedAt = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero).AddTicks(1234567),
            Occurrences = [.. _classes[1..3].Select(AsAsked)],
            ReturnOccurrence = AsAsked(_classes[3])
        }
    };

    private static BreakOccurrenceHttpResponse AsAsked(TrainingOccurrenceHttpResponse day) =>
        new() { TrainingOccurrenceId = day.Id, StartsAt = day.StartsAt };

    private static ApiException<ProblemDetails> Refusal(int status, string code, string message)
    {
        var refusal = ApiExceptions.Refused(status, message);
        refusal.Result.AdditionalProperties["domainErrors"] =
            JsonSerializer.SerializeToElement(new[] { new { errorCode = code, errorMessage = message } });
        return refusal;
    }
}
