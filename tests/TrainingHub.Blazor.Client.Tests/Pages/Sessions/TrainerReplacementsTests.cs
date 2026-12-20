using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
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
            InvitationId = administration ? null : _invitationId,
            ExpiresAt = administration ? null : start
        };
    }
}
