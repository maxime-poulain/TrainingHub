using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Pages.Account;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>
/// A member's own enrollments: what each is for, where it stands, and the way out of a session not
/// yet begun (ADR 0128).
/// </summary>
public sealed class EnrollmentsTests : ComponentTest
{
    private readonly Mock<IEnrollmentClient> _enrollments = new();

    /// <summary>Registers the enrollment client.</summary>
    public EnrollmentsTests() => Services.AddSingleton(_enrollments.Object);

    /// <summary>
    /// An enrollment reads its training's title as a link to the catalog, the seat, the price agreed
    /// to and that it is confirmed, and offers to withdraw from a session to come.
    /// </summary>
    [Fact]
    public void AConfirmedEnrollment_ReadsItsTraining_AndOffersAWayOut()
    {
        var trainingId = Guid.CreateVersion7();
        Listing(AnEnrollment(trainingId, "Domain-Driven Design in practice"));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-training a").GetAttribute("href")
            .Should().Be($"/catalog/{trainingId}"));
        page.Find(".th-enrollment-training").TextContent.Trim().Should().Be("Domain-Driven Design in practice");
        page.Find(".th-enrollment-status").TextContent.Trim().Should().Be("Confirmed");
        page.Markup.Should().Contain("544.50 € incl. VAT (450.00 € excl. VAT)");
        page.FindAll(".th-enrollment-withdraw").Should().ContainSingle();
    }

    /// <summary>
    /// A canceled session says why, as participants are told it, and offers no way out of a seat
    /// that no longer exists.
    /// </summary>
    [Fact]
    public void ACanceledSession_SaysWhy_AndOffersNoWithdrawal()
    {
        Listing(AnEnrollment(Guid.CreateVersion7(), "Event storming", sessionStatus: "Canceled", cause: "BelowMinimum", status: "Canceled"));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-status").TextContent.Trim()
            .Should().Be("Session canceled: the minimum number of participants was not reached"));
        page.FindAll(".th-enrollment-withdraw").Should().BeEmpty();
    }

    /// <summary>
    /// An enrollment canceled with its session still says so when the session could not be read,
    /// rather than reading as the participant's own withdrawal (ADR 0135).
    /// </summary>
    [Fact]
    public void AnEnrollmentCanceledWithItsSession_SaysSoEvenWithoutTheSession()
    {
        Listing(AnEnrollment(Guid.CreateVersion7(), "Event storming", status: "Canceled", sessionRead: false));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-status").TextContent.Trim()
            .Should().Be("Canceled with the session"));
        page.FindAll(".th-enrollment-withdraw").Should().BeEmpty();
    }

    /// <summary>
    /// A participant on site reads where to go and how to get in (ADR 0138).
    /// </summary>
    [Fact]
    public void AnOnsiteSeat_ReadsThePlaceAndHowToGetIn()
    {
        Listing(AnEnrollment(Guid.CreateVersion7(), "Event storming", access: new SessionAccessHttpResponse
        {
            VenueName = "Salle Ada",
            Street = "Rue Royale 12",
            PostalCode = "1000",
            City = "Brussels",
            OnsiteInstructions = "Third floor, badge at the desk"
        }));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-place").TextContent.Trim()
            .Should().Be("Salle Ada — Rue Royale 12, 1000 Brussels"));
        page.Find(".th-enrollment-access").TextContent.Should().Contain("Third floor, badge at the desk");
        page.FindAll(".th-enrollment-join").Should().BeEmpty();
    }

    /// <summary>
    /// A place with no name is written from its street alone.
    /// </summary>
    [Fact]
    public void APlaceWithNoName_IsWrittenFromItsStreet()
    {
        Listing(AnEnrollment(Guid.CreateVersion7(), "Event storming", access: new SessionAccessHttpResponse
        {
            Street = "Rue Royale 12",
            PostalCode = "1000",
            City = "Brussels"
        }));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-place").TextContent.Trim()
            .Should().Be("Rue Royale 12, 1000 Brussels"));
    }

    /// <summary>
    /// A remote participant is offered the remote room, opened in a tab of its own, with what to
    /// know first (ADR 0138).
    /// </summary>
    [Fact]
    public void ARemoteSeat_OffersTheRemoteRoom()
    {
        Listing(AnEnrollment(Guid.CreateVersion7(), "Event storming", access: new SessionAccessHttpResponse
        {
            RemoteUrl = "https://meet.example.org/ddd",
            RemoteInstructions = "Use the code shared by the trainer"
        }));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-join").GetAttribute("href")
            .Should().Be("https://meet.example.org/ddd"));
        page.Find(".th-enrollment-join").GetAttribute("target").Should().Be("_blank");
        page.Find(".th-enrollment-access").TextContent.Should().Contain("Use the code shared by the trainer");
        page.FindAll(".th-enrollment-place").Should().BeEmpty();
    }

    /// <summary>
    /// An enrollment that no longer takes part reads no access, only the city.
    /// </summary>
    [Fact]
    public void NoAccess_ShowsTheCityAlone()
    {
        Listing(AnEnrollment(Guid.CreateVersion7(), "Event storming", status: "Withdrawn"));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Markup.Should().Contain("Brussels"));
        page.FindAll(".th-enrollment-access").Should().BeEmpty();
    }

    /// <summary>
    /// Withdrawing asks first, then gives the seat back and reads the list again; backing out sends
    /// nothing.
    /// </summary>
    [Fact]
    public async Task Withdrawing_AsksFirst_ThenGivesTheSeatBack()
    {
        var enrollment = AnEnrollment(Guid.CreateVersion7(), "Domain-Driven Design in practice");
        Listing(enrollment);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.FindAll(".th-enrollment-withdraw").Should().ContainSingle());

        await page.InvokeAsync(() => page.Find(".th-enrollment-withdraw").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Withdraw from this session?"));
        dialogs.FindAll("button").Last(button => button.TextContent.Trim() == "Withdraw").Click();

        page.WaitForAssertion(() => _enrollments.Verify(client => client.WithdrawEnrollmentAsync(enrollment.Id), Times.Once));
        page.WaitForAssertion(() => Shown().Should().Contain(snackbar => snackbar.Message == "You withdrew from the session."));
        _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Exactly(2));
    }

    /// <summary>A member enrolled in nothing is sent to the catalog.</summary>
    [Fact]
    public void NoEnrollment_SendsTheMemberToTheCatalog()
    {
        Listing();

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollments-none").Should().ContainSingle());
        page.Find(".th-enrollments-none a").GetAttribute("href").Should().Be("/catalog");
    }

    private void Listing(params EnrollmentHttpResponse[] enrollments) =>
        _enrollments
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(new PagedHttpResponseOfEnrollmentHttpResponse
            {
                Items = [.. enrollments],
                Page = 1,
                TotalCount = enrollments.Length,
                TotalPages = 1
            });

    private static EnrollmentHttpResponse AnEnrollment(
        Guid trainingId,
        string title,
        string sessionStatus = "Published",
        string? cause = null,
        string status = "Confirmed",
        bool sessionRead = true,
        SessionAccessHttpResponse? access = null)
    {
        var startsAt = DateTimeOffset.UtcNow.AddDays(30);

        return new EnrollmentHttpResponse
        {
            Id = Guid.CreateVersion7(),
            TrainingSessionId = Guid.CreateVersion7(),
            Seat = "Onsite",
            AgreedPrice = new TrainingSessionPriceHttpResponse
            {
                AmountExcludingVat = 450,
                VatRate = 21,
                Vat = 94.5,
                AmountIncludingVat = 544.5
            },
            EnrolledAt = DateTimeOffset.UtcNow.AddDays(-2),
            Status = status,
            Session = sessionRead ? new EnrollmentSessionHttpResponse
            {
                Id = Guid.CreateVersion7(),
                TrainingId = trainingId,
                TrainingTitle = title,
                Status = sessionStatus,
                CancellationCause = cause,
                Mode = "Onsite",
                City = "Brussels",
                Occurrences =
                [
                    new EnrollmentOccurrenceHttpResponse
                    {
                        Id = Guid.CreateVersion7(),
                        StartsAt = startsAt,
                        EndsAt = startsAt.AddHours(3),
                        Seat = "Onsite",
                        SeatChangesUntil = startsAt.AddHours(-48)
                    }
                ],
                Access = access
            } : null
        };
    }
}
