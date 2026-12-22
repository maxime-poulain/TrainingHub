using AwesomeAssertions;
using Bunit;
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
    public EnrollDialogTests() => Services.AddSingleton(_enrollments.Object);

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

    private async Task<(IRenderedComponent<MudDialogProvider> Dialog, IDialogReference Reference)> OpenAsync(
        OfferedSessionHttpResponse session)
    {
        var dialog = Render<MudDialogProvider>();
        var dialogService = Services.GetRequiredService<IDialogService>();
        var parameters = new DialogParameters<EnrollDialog> { { component => component.Session, session } };

        var reference = await dialog.InvokeAsync(() => dialogService.ShowAsync<EnrollDialog>("Enroll in this session", parameters));

        return (dialog, reference);
    }
}
