using System.Globalization;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Administration;
using TrainingHub.Blazor.Client.Pages.Sessions;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages.Sessions;

/// <summary>One invitation receives one explicit answer for the whole selection.</summary>
public sealed class TrainerReplacementsTests : ComponentTest
{
    private readonly Mock<ITrainerReplacementClient> _trainer = new();
    private readonly Mock<ITrainerReplacementAdministrationClient> _admin = new();
    private readonly Guid _sessionId = Guid.CreateVersion7();
    private readonly Guid _invitationId = Guid.CreateVersion7();

    /// <summary>Register both generated clients.</summary>
    public TrainerReplacementsTests()
    {
        Services.AddSingleton(_trainer.Object);
        Services.AddSingleton(_admin.Object);
    }

    /// <summary>The invited trainer sees a single pair of controls for two classes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OneAnswer_CoversAllSelectedClasses(bool accept)
    {
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(Duties(false));
        var page = Render<TrainerReplacements>();

        page.FindAll(".th-replacement-accept").Should().ContainSingle();
        page.FindAll(".th-replacement-decline").Should().ContainSingle();
        page.Find(accept ? ".th-replacement-accept" : ".th-replacement-decline").Click();

        _trainer.Verify(client => client.AnswerTrainerReplacementAsync(It.Is<ReplacementAnswerHttpRequest>(
            answer => answer.TrainingSessionId == _sessionId && answer.InvitationId == _invitationId && answer.Accept == accept)),
            Times.Once());
        _admin.VerifyNoOtherCalls();
    }

    /// <summary>A replacement who cannot move a class to a booked room can still decline.</summary>
    [Fact]
    public void ABookedRoom_LeavesTheInvitationOpenWithTheRefusal()
    {
        var duties = Duties(false);
        var slot = duties.Items.Single().Slots.First();
        slot.ProposedStart = slot.StartsAt.AddHours(1);
        slot.ProposedEnd = slot.EndsAt.AddHours(1);
        duties.Items.Single().Slots = [slot];
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(duties);
        _trainer.Setup(client => client.AnswerTrainerReplacementAsync(
                It.Is<ReplacementAnswerHttpRequest>(answer => answer.Accept == true)))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, ApiExceptions.RoomUnavailable));
        var page = Render<TrainerReplacements>();

        page.Find(".th-replacement-accept").Click();

        page.WaitForAssertion(() => page.Find(".th-replacement-refusal").TextContent.Trim().Should().Be(ApiExceptions.RoomUnavailable));
        Shown().Should().BeEmpty();

        page.Find(".th-replacement-decline").Click();
        page.WaitForAssertion(() => page.FindAll(".th-replacement-refusal").Should().BeEmpty());
        _trainer.Verify(client => client.AnswerTrainerReplacementAsync(
            It.Is<ReplacementAnswerHttpRequest>(answer => answer.Accept == false)), Times.Once());
    }

    /// <summary>Administration can flag both appointments without consent on behalf of a colleague.</summary>
    [Fact]
    public void Administration_ReportsAbsenceWithoutImpersonation()
    {
        _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(Duties(true));
        var page = Render<ReplacementAdministration>();
        page.FindAll(".th-replacement-accept").Should().BeEmpty();

        page.Find(".th-replacement-all").Click();
        page.Find(".th-replacement-report").Click();

        _admin.Verify(client => client.ProposeTrainerReplacementForAdministrationAsync(It.Is<ReplacementProposalHttpRequest>(
            proposal => proposal.TrainingSessionId == _sessionId && proposal.CandidateId == null && proposal.OccurrenceIds.Count == 2)),
            Times.Once());
        _trainer.VerifyNoOtherCalls();
    }

    /// <summary>Canceling the confirmation leaves the appointment intact and makes no request.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PostponeNow_RequiresConfirmationAndNoCandidate(bool confirm)
    {
        var pageData = Duties(true);
        var appointment = pageData.Items.Single().Slots.First();
        _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(pageData);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<ReplacementAdministration>();

        await page.InvokeAsync(() => page.Find(".th-postpone").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Postpone this class?"));
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == (confirm ? "Postpone now" : "Cancel")).Click();

        page.WaitForAssertion(() => _admin.Verify(client => client.PostponeOccurrenceForAdministrationAsync(
            It.Is<PostponeOccurrenceHttpRequest>(request => request.OccurrenceId == appointment.OccurrenceId
                && request.TrainingSessionId == _sessionId && request.ExpectedStart == appointment.StartsAt)),
            confirm ? Times.Once() : Times.Never()));
        _admin.Verify(client => client.ProposeTrainerReplacementForAdministrationAsync(It.IsAny<ReplacementProposalHttpRequest>()),
            Times.Never());
        _trainer.VerifyNoOtherCalls();
    }

    /// <summary>
    /// A class awaiting a new date says since when, to its trainer and to administration alike and
    /// in every language, so an old postponement reads as one. A class only awaiting cover says so
    /// instead (ENR-56, #310).
    /// </summary>
    /// <param name="administration">Whether administration reads the schedule.</param>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="since">How a class awaiting its date is worded.</param>
    /// <param name="uncovered">How a class awaiting cover is worded.</param>
    [Theory]
    [InlineData(false, "en", "Postponed on {0}, new date pending", "Replacement needed")]
    [InlineData(false, "fr", "Reporté le {0}, nouvelle date à convenir", "Remplaçant recherché")]
    [InlineData(false, "ru", "Перенос объявлен: {0}. Новая дата уточняется.", "Требуется замена")]
    [InlineData(true, "en", "Postponed on {0}, new date pending", "Replacement needed")]
    public void AClassAwaitingADate_SaysSinceWhen(bool administration, string culture, string since, string uncovered)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var postponedAt = new DateTimeOffset(2030, 3, 20, 9, 30, 0, TimeSpan.Zero);
            var duties = Duties(administration);
            var slots = duties.Items.Single().Slots;
            slots.First().NeedsReplacement = true;
            slots.First().Postponed = true;
            slots.First().PostponedAt = postponedAt;
            slots.Last().NeedsReplacement = true;
            _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(duties);
            _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(duties);

            var holds = administration
                ? Render<ReplacementAdministration>().FindAll(".th-replacement-hold")
                : Render<TrainerReplacements>().FindAll(".th-replacement-hold");

            holds.Select(hold => hold.TextContent.Trim()).Should().Equal(
                string.Format(CultureInfo.InvariantCulture, since, SessionTimes.Day(postponedAt)), uncovered);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>A postponement read without its instant still says that a new date is pending.</summary>
    [Fact]
    public void APostponementReadWithoutItsInstant_StillSaysANewDateIsPending()
    {
        var duties = Duties(true);
        duties.Items.Single().Slots.First().Postponed = true;
        _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(duties);

        var page = Render<ReplacementAdministration>();

        page.FindAll(".th-replacement-hold").Should().ContainSingle()
            .Which.TextContent.Trim().Should().Be("Postponed, new date pending");
    }

    /// <summary>A candidate change invalidates the earlier confirmation of competence.</summary>
    [Fact]
    public void Qualification_MustBeConfirmedForTheSelectedColleague()
    {
        _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(Duties(true));
        var page = Render<ReplacementAdministration>();
        page.Find(".th-replacement-all").Click();
        page.Find("input[type=text]").Input(Guid.CreateVersion7().ToString());
        page.Find(".th-replacement-invite").HasAttribute("disabled").Should().BeTrue();
        page.Find(".th-qualification input").Change(true);
        page.Find(".th-replacement-invite").HasAttribute("disabled").Should().BeFalse();
        var candidate = Guid.CreateVersion7();
        page.Find("input[type=text]").Input(candidate.ToString());
        page.Find(".th-replacement-invite").HasAttribute("disabled").Should().BeTrue();
        page.Find(".th-qualification input").Change(true);
        page.Find(".th-replacement-invite").Click();

        _admin.Verify(client => client.ProposeTrainerReplacementForAdministrationAsync(It.Is<ReplacementProposalHttpRequest>(
            proposal => proposal.CandidateId == candidate && proposal.QualificationConfirmed && proposal.OccurrenceIds.Count == 2)),
            Times.Once());
    }

    /// <summary>A confirmed replacement can see reports before attendance opens.</summary>
    [Fact]
    public void OnlyTheAssignedClass_OffersAbsenceReports()
    {
        var duties = Duties(false);
        var assigned = duties.Items.Single().Slots.First();
        assigned.InvitationId = null;
        assigned.CanViewAbsences = true;
        _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(duties);
        var attendance = new Mock<IAttendanceClient>();
        attendance.Setup(client => client.GetAbsenceReportsAsync(_sessionId, assigned.OccurrenceId, 1, 10))
            .ReturnsAsync(new PagedHttpResponseOfAbsenceReportHttpResponse { Items = [], Page = 1, TotalPages = 1 });
        Services.AddSingleton(attendance.Object);

        var page = Render<TrainerReplacements>();
        page.FindAll(".th-absences-toggle").Should().ContainSingle();
        page.Find(".th-absences-toggle").Click();

        page.WaitForAssertion(() => page.FindAll(".th-absences-empty").Should().ContainSingle());
        attendance.Verify(client => client.GetAbsenceReportsAsync(_sessionId, assigned.OccurrenceId, 1, 10), Times.Once);
    }

    private PagedHttpResponseOfReplacementSessionHttpResponse Duties(bool administration)
    {
        var start = new DateTimeOffset(2030, 3, 25, 8, 0, 0, TimeSpan.Zero);
        return new PagedHttpResponseOfReplacementSessionHttpResponse
        {
            Page = 1,
            TotalPages = 1,
            Items =
            [
                new ReplacementSessionHttpResponse
                {
                    TrainingSessionId = _sessionId,
                    Title = "Test",
                    Slots = [Slot(start), Slot(start.AddDays(1))]
                }
            ]
        };

        ReplacementSlotHttpResponse Slot(DateTimeOffset begins) => new()
        {
            OccurrenceId = Guid.CreateVersion7(),
            StartsAt = begins,
            EndsAt = begins.AddHours(2),
            CanPropose = administration,
            CanPostpone = administration,
            InvitationId = administration ? null : _invitationId,
            ExpiresAt = administration ? null : start
        };
    }
}
