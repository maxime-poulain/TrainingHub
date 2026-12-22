using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Components;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components;

/// <summary>
/// The enrollment dialog: the seat asked for, the enrollment sent, and a refusal read where another
/// seat can still be chosen (ADR 0128). Rendered through <see cref="MudDialogProvider"/>, because
/// that is where a dialog lives.
/// </summary>
public sealed class EnrollDialogTests : ComponentTest
{
    private readonly Mock<IEnrollmentClient> _enrollments = new();

    /// <summary>Registers the enrollment client.</summary>
    public EnrollDialogTests()
    {
        Services.AddSingleton(_enrollments.Object);
        Stating(null);
    }

    /// <summary>
    /// A session offering both kinds asks which, and the seat chosen is the one sent; the dialog then
    /// closes enrolled.
    /// </summary>
    [Fact]
    public async Task BothKindsOffered_TheSeatChosen_IsTheOneSent()
    {
        var session = OfferedSessionSamples.Offered("Hybrid", onsiteLeft: 2);
        var (dialog, reference) = await OpenAsync(session);

        dialog.FindAll(".th-enroll-seats input[type=radio]").Should().HaveCount(2);
        dialog.FindAll("input[type=radio]")[1].Click();
        dialog.Find(".th-enroll-confirm").Click();

        dialog.WaitForAssertion(() => reference.Result.IsCompleted.Should().BeTrue());
        (await reference.Result)!.Data.Should().Be(true);
        _enrollments.Verify(client => client.EnrollInTrainingSessionAsync(It.Is<EnrollInTrainingSessionHttpRequest>(
            request => request.TrainingSessionId == session.Id && request.Seat == "Remote")));
    }

    /// <summary>A session offering one kind asks nothing, and sends that kind.</summary>
    [Fact]
    public async Task OneKindOffered_AsksNothing_AndSendsIt()
    {
        var (dialog, _) = await OpenAsync(OfferedSessionSamples.Offered("Remote", onsiteLeft: null));

        dialog.FindAll(".th-enroll-seats").Should().BeEmpty();
        dialog.Find(".th-enroll-seat").TextContent.Trim().Should().Be("Remote");
        dialog.Find(".th-enroll-price").TextContent.Trim()
            .Should().Be("You will pay 544.50 € incl. VAT: the price of the session today, whatever it becomes later.");

        dialog.Find(".th-enroll-confirm").Click();

        dialog.WaitForAssertion(() => _enrollments.Verify(client => client.EnrollInTrainingSessionAsync(
            It.Is<EnrollInTrainingSessionHttpRequest>(request => request.Seat == "Remote"))));
    }

    /// <summary>
    /// A hybrid session whose room is full still takes a remote participant, and asks nothing: the
    /// remote room is the one kind of seat left.
    /// </summary>
    [Fact]
    public async Task AFullRoomBesideARemoteRoom_OffersTheRemoteSeatAlone()
    {
        var (dialog, _) = await OpenAsync(OfferedSessionSamples.Offered("Hybrid", onsiteLeft: 0));

        dialog.FindAll(".th-enroll-seats").Should().BeEmpty();
        dialog.Find(".th-enroll-seat").TextContent.Trim().Should().Be("Remote");
    }

    /// <summary>
    /// Before agreeing, the member reads a day awaiting a new date as the former slot it is, beside
    /// the day that kept its date (ENR-55).
    /// </summary>
    [Fact]
    public async Task ADayAwaitingANewDate_IsNamedAsAFormerSlot_BeforeTheMemberAgrees()
    {
        var session = OfferedSessionSamples.Offered("Remote", onsiteLeft: null);
        var dated = session.Occurrences.Single();
        var undated = new SessionOccurrenceHttpResponse
        {
            StartsAt = dated.StartsAt.AddDays(-7),
            EndsAt = dated.EndsAt.AddDays(-7),
            Postponed = true
        };
        session.Occurrences = [undated, dated];

        var (dialog, _) = await OpenAsync(session);

        dialog.FindAll(".th-enroll-occurrence").Select(day => day.TextContent.Trim()).Should().Equal(
            $"Was planned for {SessionTimes.Day(undated.StartsAt)}, {SessionTimes.Time(undated.StartsAt)} – {SessionTimes.Time(undated.EndsAt)}. New date pending.",
            $"{SessionTimes.Day(dated.StartsAt)}, {SessionTimes.Time(dated.StartsAt)} – {SessionTimes.Time(dated.EndsAt)}");
    }

    /// <summary>Only the explicit second choice lets the dialog close as enrolled.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TravelWarning_AsksBeforeRetrying(bool accept)
    {
        _enrollments.Setup(client => client.EnrollInTrainingSessionAsync(
            It.Is<EnrollInTrainingSessionHttpRequest>(request => request.TravelAcknowledgment == null)))
            .ThrowsAsync(ApiExceptions.TravelWarning("current"));
        var (dialog, reference) = await OpenAsync(OfferedSessionSamples.Offered("Onsite", onsiteLeft: 2));

        await dialog.InvokeAsync(() => dialog.Find(".th-enroll-confirm").Click());
        dialog.WaitForAssertion(() => dialog.Markup.Should().Contain("15/60 min"));
        dialog.FindAll("button").Single(button => button.TextContent.Trim() == (accept ? "Accept and continue" : "Go back")).Click();

        dialog.WaitForAssertion(() => reference.Result.IsCompleted.Should().Be(accept));
        _enrollments.Verify(client => client.EnrollInTrainingSessionAsync(
            It.Is<EnrollInTrainingSessionHttpRequest>(request => request.TravelAcknowledgment == "current")),
            accept ? Times.Once() : Times.Never());
    }

    /// <summary>A refusal is read in the dialog, which stays open.</summary>
    [Fact]
    public async Task ARefusal_IsReadInTheDialog_WhichStaysOpen()
    {
        _enrollments
            .Setup(client => client.EnrollInTrainingSessionAsync(It.IsAny<EnrollInTrainingSessionHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(409, "You already hold a seat in this session."));
        var (dialog, reference) = await OpenAsync(OfferedSessionSamples.Offered("Onsite", onsiteLeft: 2));

        dialog.Find(".th-enroll-confirm").Click();

        dialog.WaitForAssertion(() => dialog.Find(".th-enroll-error").TextContent.Trim()
            .Should().Be("You already hold a seat in this session."));
        reference.Result.IsCompleted.Should().BeFalse();
    }

    /// <summary>
    /// A training with prerequisites shows them and takes no enrollment until the member declares
    /// them, and the declaration names the text shown (ENR-90). Taking the declaration back counts.
    /// </summary>
    /// <param name="transfer">Whether the member replaces a seat they hold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Prerequisites_AreShownAndDeclared_BeforeTheEnrollmentIsSent(bool transfer)
    {
        Stating("Basic SQL.\nA laptop.", "first");
        var replaced = transfer ? new EnrollmentHttpResponse { Id = Guid.CreateVersion7(), Seat = "Onsite" } : null;
        var (dialog, reference) = await OpenAsync(OfferedSessionSamples.Offered("Onsite", onsiteLeft: 2), replaced);

        dialog.Find(".th-prerequisites-text").TextContent.Should().Be("Basic SQL.\nA laptop.");
        dialog.Find(".th-prerequisites").TextContent.Should().Contain("Nobody checks your level.");
        dialog.Find(".th-enroll-confirm").HasAttribute("disabled").Should().BeTrue();

        Declare(dialog, true);
        Declare(dialog, false);
        dialog.Find(".th-enroll-confirm").HasAttribute("disabled").Should().BeTrue();

        Declare(dialog, true);
        dialog.Find(".th-enroll-confirm").Click();

        dialog.WaitForAssertion(() => reference.Result.IsCompleted.Should().BeTrue());
        _enrollments.Verify(client => client.EnrollInTrainingSessionAsync(It.Is<EnrollInTrainingSessionHttpRequest>(
            request => request.PrerequisitesReference == "first" && request.TransferFromEnrollmentId == (replaced == null ? null : replaced.Id))), Times.Once);
    }

    /// <summary>A training that states none asks nothing, and nothing is declared for the member (ENR-90).</summary>
    [Fact]
    public async Task NoPrerequisites_AsksNothing_AndDeclaresNothing()
    {
        var (dialog, _) = await OpenAsync(OfferedSessionSamples.Offered("Onsite", onsiteLeft: 2));

        dialog.FindAll(".th-prerequisites, .th-prerequisites-failed").Should().BeEmpty();
        dialog.Find(".th-enroll-confirm").Click();

        dialog.WaitForAssertion(() => _enrollments.Verify(client => client.EnrollInTrainingSessionAsync(
            It.Is<EnrollInTrainingSessionHttpRequest>(request => request.PrerequisitesReference == null)), Times.Once));
    }

    /// <summary>
    /// A text changed since the member read it is refused, and the dialog shows the current one with
    /// nothing declared about it (ENR-92).
    /// </summary>
    [Fact]
    public async Task PrerequisitesChangedMeanwhile_ShowTheNewText_AndAskAgain()
    {
        _enrollments.SetupSequence(client => client.GetSessionPrerequisitesAsync(It.IsAny<Guid>()))
            .ReturnsAsync(new SessionPrerequisitesHttpResponse { Text = "Basic SQL.", Reference = "first" })
            .ReturnsAsync(new SessionPrerequisitesHttpResponse { Text = "Advanced SQL.", Reference = "second" });
        _enrollments.Setup(client => client.EnrollInTrainingSessionAsync(
            It.Is<EnrollInTrainingSessionHttpRequest>(request => request.PrerequisitesReference == "first")))
            .ThrowsAsync(ApiExceptions.PrerequisitesChanged());
        var (dialog, reference) = await OpenAsync(OfferedSessionSamples.Offered("Onsite", onsiteLeft: 2));

        Declare(dialog, true);
        dialog.Find(".th-enroll-confirm").Click();

        dialog.WaitForAssertion(() => dialog.Find(".th-prerequisites-text").TextContent.Should().Be("Advanced SQL."));
        dialog.Find(".th-enroll-error").TextContent.Should().Contain("The prerequisites changed since you read them.");
        // Brought into view: the text above it can fill a phone.
        dialog.WaitForAssertion(() => Focused().Should().Be(ReferenceTo(dialog, ".th-enroll-errors")));
        dialog.Find(".th-enroll-confirm").HasAttribute("disabled").Should().BeTrue();
        reference.Result.IsCompleted.Should().BeFalse();

        Declare(dialog, true);
        dialog.Find(".th-enroll-confirm").Click();
        dialog.WaitForAssertion(() => reference.Result.IsCompleted.Should().BeTrue());
    }

    /// <summary>Prerequisites that cannot be read are never confirmed unseen: the member loads them again.</summary>
    [Fact]
    public async Task PrerequisitesThatCannotBeRead_HoldTheEnrollment_UntilTheyAre()
    {
        _enrollments.SetupSequence(client => client.GetSessionPrerequisitesAsync(It.IsAny<Guid>()))
            .ThrowsAsync(ApiExceptions.Unreachable())
            .ReturnsAsync(new SessionPrerequisitesHttpResponse { Text = "Basic SQL.", Reference = "first" });
        var (dialog, _) = await OpenAsync(OfferedSessionSamples.Offered("Onsite", onsiteLeft: 2));

        dialog.WaitForAssertion(() => dialog.FindAll(".th-prerequisites-failed").Should().ContainSingle());
        dialog.Find(".th-enroll-confirm").HasAttribute("disabled").Should().BeTrue();

        var step = ReferenceTo(dialog, ".th-prerequisites-step");
        dialog.Find(".th-prerequisites-retry").Click();

        dialog.WaitForAssertion(() => dialog.Find(".th-prerequisites-text").TextContent.Should().Be("Basic SQL."));
        dialog.FindAll(".th-prerequisites-failed").Should().BeEmpty();
        // The button pressed is gone, and the focus stays in the dialog, where Escape is heard.
        Focused().Should().Be(step);
        dialog.FindAll(".th-prerequisites-step").Should().ContainSingle();
    }

    // What the training states when the dialog asks; none when there is no text.
    private void Stating(string? text, string? reference = null)
        => _enrollments.Setup(client => client.GetSessionPrerequisitesAsync(It.IsAny<Guid>()))
            .ReturnsAsync(new SessionPrerequisitesHttpResponse { Text = text, Reference = reference });

    // The last element focused: opening the dialog moves the focus too.
    private string Focused() => JSInterop.Invocations
        .Last(invocation => invocation.Identifier.EndsWith("domWrapper.focus", StringComparison.Ordinal))
        .Arguments[0].Should().BeOfType<ElementReference>().Which.Id;

    private static string? ReferenceTo(IRenderedComponent<MudDialogProvider> dialog, string selector)
        => dialog.Find(selector).GetAttribute("blazor:elementReference");

    private static void Declare(IRenderedComponent<MudDialogProvider> dialog, bool declared)
        => dialog.Find(".th-prerequisites input[type=checkbox]").Change(declared);

    private async Task<(IRenderedComponent<MudDialogProvider> Dialog, IDialogReference Reference)> OpenAsync(
        OfferedSessionHttpResponse session, EnrollmentHttpResponse? transferFrom = null)
    {
        var dialog = Render<MudDialogProvider>();
        var dialogService = Services.GetRequiredService<IDialogService>();
        var parameters = new DialogParameters<EnrollDialog> { { component => component.Session, session } };
        if (transferFrom is not null)
        {
            parameters.Add(component => component.TransferFrom, transferFrom);
        }

        var reference = await dialog.InvokeAsync(() => dialogService.ShowAsync<EnrollDialog>("Enroll in this session", parameters));

        return (dialog, reference);
    }
}
