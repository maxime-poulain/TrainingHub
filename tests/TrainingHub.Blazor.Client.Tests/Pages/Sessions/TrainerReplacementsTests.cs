using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Pages.Administration;
using TrainingHub.Blazor.Client.Pages.Sessions;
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

    /// <summary>Show a single review for the pending appointment alongside an unaffected date.</summary>
    [Fact]
    public void Administration_SeesOneReviewForAnOverduePostponement()
    {
        var duties = Duties(true);
        var slot = duties.Items.Single().Slots.First();
        slot.Postponed = true;
        slot.DaysPending = 14;
        slot.ReviewDue = true;
        _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(duties);

        var page = Render<ReplacementAdministration>();

        page.Markup.Should().Contain("Days awaiting a new date: 14");
        page.FindAll(".th-review-due").Should().ContainSingle();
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
