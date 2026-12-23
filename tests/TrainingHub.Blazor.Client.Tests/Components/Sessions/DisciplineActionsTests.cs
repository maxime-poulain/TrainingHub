using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>Decisions and meeting evidence stay separate from the participant's payment status.</summary>
public sealed class DisciplineActionsTests : ComponentTest
{
    private readonly Mock<ITrainingSessionClient> _trainer = new();
    private readonly Mock<IEnrollmentAdministrationClient> _center = new();
    private readonly DisciplineCaseHttpResponse _case = new()
    {
        TrainingSessionId = Guid.CreateVersion7(),
        EnrollmentId = Guid.CreateVersion7(),
        TrainingTitle = "Software design",
        StartsAt = new DateTimeOffset(2027, 3, 10, 8, 0, 0, TimeSpan.Zero),
        EndsAt = new DateTimeOffset(2027, 3, 10, 12, 0, 0, TimeSpan.Zero),
        InProgress = true,
        Reprimands = [new ReprimandHttpResponse { Index = 4, Severity = "Minor", Justification = "Private incident" }]
    };

    private int _changes;

    /// <summary>Register both client surfaces.</summary>
    public DisciplineActionsTests()
    {
        Services.AddSingleton(_trainer.Object);
        Services.AddSingleton(_center.Object);
    }

    /// <summary>Recording a justified reprimand never calls the exclusion endpoint.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reprimand_DoesNotExclude(bool administrator)
    {
        var view = Review(administrator);
        view.Find(".th-save-reprimand").HasAttribute("disabled").Should().BeTrue();
        await view.InvokeAsync(() => view.FindComponent<MudSelect<string>>().Instance.ValueChanged.InvokeAsync("Serious"));
        view.Find(".th-reprimand-note textarea").Input("  Repeated interruption  ");
        view.Find(".th-save-reprimand").Click();
        view.WaitForAssertion(() => _changes.Should().Be(1));

        _trainer.Verify(api => api.RecordReprimandAsync(_case.TrainingSessionId, _case.EnrollmentId,
            It.Is<RecordReprimandHttpRequest>(entry => entry.Severity == "Serious" && entry.Justification == "Repeated interruption")),
            administrator ? Times.Never() : Times.Once());
        _center.Verify(api => api.RecordReprimandAsAdministratorAsync(_case.TrainingSessionId, _case.EnrollmentId,
            It.IsAny<RecordReprimandHttpRequest>()), administrator ? Times.Once() : Times.Never());
        _trainer.VerifyNoOtherCalls();
        _center.VerifyNoOtherCalls();
    }

    /// <summary>Only the center can set an entry aside, including after closure.</summary>
    [Fact]
    public void Correction_RetainsTheIncidentAndRequiresJustification()
    {
        _case.InProgress = false;
        Review(false).FindAll(".th-correct-reprimand").Should().BeEmpty();
        var view = Review(true);
        view.Find(".th-correct-reprimand").Click();
        view.Find(".th-keep-reprimand").Click();
        view.Find(".th-correct-reprimand").Click();
        view.Find(".th-save-reprimand").HasAttribute("disabled").Should().BeTrue();
        view.Find(".th-reprimand-note textarea").Input("Wrong participant");
        view.Find(".th-save-reprimand").Click();
        _center.Verify(api => api.CorrectReprimandAsync(_case.TrainingSessionId, _case.EnrollmentId,
            It.Is<CorrectReprimandHttpRequest>(entry => entry.Index == 4 && entry.Justification == "Wrong participant")), Times.Once);
    }

    /// <summary>Staff record the meeting, a possible refusal and a subsequent signature in order.</summary>
    [Theory]
    [InlineData(true, "Video", "Electronic")]
    [InlineData(false, "InPerson", "Handwritten")]
    public void Handover_AfterRefusalSigningIsStillAvailable(bool administrator, string meeting, string method)
    {
        _case.ExcludedAt = _case.StartsAt.AddMinutes(40);
        _case.Motive = "Theft";
        _case.RefundDue = administrator ? 775 : null;
        _case.Explanation = "Item taken from the room";
        var view = Review(administrator);
        var document = view.Find(".th-exclusion-document").TextContent;
        document.Should().Contain("Ada Lovelace").And.Contain("Software design")
            .And.Contain("Item taken from the room").And.NotContain("Private incident");
        document.Should().Contain(administrator ? "775" : "pending confirmation").And.Contain("I acknowledge");
        view.FindAll(".th-document-Refused").Should().BeEmpty();
        view.Find($".th-document-{meeting}").Click();
        _case.MeetingMode = meeting;
        _case.DeliveredAt = _case.ExcludedAt;
        _case.SignatureDeadline = _case.DeliveredAt.Value.AddDays(31);
        view.Render();
        view.Find(".th-document-Refused").Click();
        _case.RefusedAt = _case.DeliveredAt;
        view.Render();
        view.FindAll(".th-document-Refused").Should().BeEmpty();
        view.Find($".th-document-{method}").Click();
        _case.SignatureMethod = method;
        _case.SignedAt = _case.DeliveredAt.Value.AddDays(1);
        _case.CanPay = true;
        view.Render();
        view.FindAll(".th-document-Electronic, .th-document-Handwritten").Should().BeEmpty();
        view.Find(".th-payment-status").TextContent.Should().Contain("permits payment");
        _changes.Should().Be(3);
        foreach (var action in new[] { meeting, "Refused", method })
        {
            _trainer.Verify(api => api.RecordExclusionDocumentAsync(_case.TrainingSessionId, _case.EnrollmentId,
                It.Is<ExclusionDocumentHttpRequest>(request => request.Action == action)), administrator ? Times.Never() : Times.Once());
            _center.Verify(api => api.RecordExclusionDocumentAsAdministratorAsync(_case.TrainingSessionId, _case.EnrollmentId,
                It.Is<ExclusionDocumentHttpRequest>(request => request.Action == action)), administrator ? Times.Once() : Times.Never());
        }
    }

    /// <summary>
    /// FIN-02, FIN-24. With nothing to refund the document keeps the time to sign, and neither it nor the
    /// screen speaks of an amount or a payment. The price is not known here, so nothing says "free".
    /// </summary>
    [Fact]
    public void ADocumentWithNothingToRefund_SpeaksOfNoRefund()
    {
        _case.ExcludedAt = _case.StartsAt.AddMinutes(40);
        _case.RefundDue = 0;

        var view = Review(true);

        view.Find(".th-exclusion-document").TextContent.Should().Contain("31 calendar days")
            .And.NotContainAny("0.00", "efund", "payment", "free");
        view.FindAll(".th-payment-status").Should().BeEmpty();
    }

    /// <summary>A stale action cannot imply a successful change.</summary>
    [Fact]
    public void FailedHandover_ShowsAnError()
    {
        _case.ExcludedAt = _case.StartsAt.AddMinutes(40);
        _trainer.Setup(api => api.RecordExclusionDocumentAsync(_case.TrainingSessionId, _case.EnrollmentId,
            It.IsAny<ExclusionDocumentHttpRequest>())).ThrowsAsync(new HttpRequestException());
        var view = Review(false);
        view.Find(".th-document-InPerson").Click();
        view.Find(".th-discipline-failed").TextContent.Should().NotBeNullOrWhiteSpace();
        _changes.Should().Be(0);
    }

    private IRenderedComponent<DisciplineActions> Review(bool administrator) =>
        Render<DisciplineActions>(parameters => parameters
            .Add(view => view.Case, _case)
            .Add(view => view.Name, "Ada Lovelace")
            .Add(view => view.Administrator, administrator)
            .Add(view => view.Changed, () => { _changes++; }));
}
