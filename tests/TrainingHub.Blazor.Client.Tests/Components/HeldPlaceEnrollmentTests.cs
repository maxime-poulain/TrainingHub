using System.Globalization;
using System.Text.Json;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Authorization;
using TrainingHub.Blazor.Client.Components;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components;

/// <summary>
/// The offer of a session whose room is full, read by the member for whom one of its places is held (ENR-103, ADR 0211).
/// </summary>
public sealed class HeldPlaceEnrollmentTests : ComponentTest
{
    private static readonly Guid TrainingId = Guid.CreateVersion7();

    private readonly Mock<IOfferedSessionClient> _sessions = new();
    private readonly Mock<IEnrollmentClient> _enrollments = new();
    private readonly EnrollmentHttpResponse _missed = AnEnrollment(TrainingId);

    /// <summary>A member who missed a class of the training.</summary>
    public HeldPlaceEnrollmentTests()
    {
        _enrollments.Setup(client => client.GetSessionPrerequisitesAsync(It.IsAny<Guid>())).ReturnsAsync(new SessionPrerequisitesHttpResponse());
        Mine(_missed);
        Services.AddSingleton(_sessions.Object);
        Services.AddSingleton(_enrollments.Object);
    }

    /// <summary>The place held is theirs to enroll with, onsite, once they read what becomes of it.</summary>
    [Theory]
    [InlineData("en", "Onsite", "On site: full, except for the place held for your make-up class",
        "Enrolling releases the place held for your make-up class and uses none of your three proposals.")]
    [InlineData("fr", "Hybrid", "En présentiel : complet, sauf la place réservée pour votre séance de rattrapage",
        "Votre inscription libère la place réservée pour votre séance de rattrapage et ne vous coûte aucune de vos trois propositions.")]
    [InlineData("ru", "Onsite", "Очно: мест нет, кроме закреплённого за вами для отработки",
        "При записи место, закреплённое за вами для отработки, освободится, и ни одно из трёх предложений не будет использовано.")]
    public void TheirOwnHeldPlace_IsOfferedInsteadOfTheWaitingList(string culture, string mode, string seats, string consequence)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            SignIn();
            var session = Offering(mode);
            Holding(session.Id);

            var (list, dialogs) = Open();

            list.Find(".th-offered-onsite").TextContent.Trim().Should().Be(seats);
            list.FindAll(".th-offered-full, .th-waiting-list").Should().BeEmpty();

            list.Find(".th-offered-enroll").Click();
            dialogs.WaitForAssertion(() => dialogs.Find(".th-enroll-held-place").TextContent.Trim().Should().Be(consequence));
            Mine();
            Offering(mode, session.Id);
            dialogs.Find(".th-enroll-confirm").Click();

            list.WaitForAssertion(() => list.FindAll(".th-waiting-list").Should().ContainSingle("the room is full once they are enrolled"));
            _enrollments.Verify(client => client.EnrollInTrainingSessionAsync(It.Is<EnrollInTrainingSessionHttpRequest>(
                request => request.TrainingSessionId == session.Id && request.Seat == "Onsite")), Times.Once);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// Everybody else reads a full room: a place held in another session, a proposal whose time is over, a request
    /// that holds nothing, a class confirmed already or taken remotely, and a proposal made before places were held.
    /// </summary>
    [Theory]
    [InlineData("Proposed", "Onsite", 60, false)]
    [InlineData("Proposed", "Onsite", -1, true)]
    [InlineData("Requested", null, -1, true)]
    [InlineData("Booked", "Onsite", 60, true)]
    [InlineData("Proposed", "Remote", 60, true)]
    [InlineData("Proposed", null, 60, true)]
    public void WithoutAPlaceHeldInThatRoom_TheSessionIsFull(string status, string? seat, int minutesLeft, bool here)
    {
        SignIn();
        var session = Offering("Onsite");
        Holding(here ? session.Id : Guid.CreateVersion7(), status, seat, minutesLeft);

        var (list, _) = Open();

        ReadsFull(list);
    }

    /// <summary>A visitor reads a full room, and nothing private is asked for them.</summary>
    [Fact]
    public void AVisitor_ReadsAFullSession_AndNoEnrollmentIsAskedFor()
    {
        AddAuthorization();
        Offering("Onsite");

        var (list, _) = Open();

        list.FindAll(".th-offered-full").Should().ContainSingle();
        list.FindAll(".th-offered-enroll, .th-waiting-list, .th-offered-sign-in").Should().BeEmpty();
        NothingPrivateWasRead();
    }

    /// <summary>A room with seats left asks nothing more of a member's own enrollments.</summary>
    [Fact]
    public void ARoomWithSeatsLeft_ReadsNoEnrollment()
    {
        SignIn();
        Offering("Onsite", seatsLeft: 1);

        var (list, _) = Open();

        list.FindAll(".th-offered-enroll").Should().ContainSingle();
        NothingPrivateWasRead();
    }

    /// <summary>Only the enrollments that may have missed a class of this training are read in full, on every page.</summary>
    [Fact]
    public void TheHeldPlace_IsFoundOnAnyPage_AndNoOtherEnrollmentIsReadInFull()
    {
        SignIn();
        var session = Offering("Onsite");
        var elsewhere = AnEnrollment(Guid.CreateVersion7());
        _enrollments.Setup(client => client.GetMineAsync(1, 100)).ReturnsAsync(APage(2, elsewhere));
        _enrollments.Setup(client => client.GetMineAsync(2, 100)).ReturnsAsync(APage(2, _missed));
        Holding(session.Id);

        var (list, _) = Open();

        list.FindAll(".th-offered-enroll").Should().ContainSingle();
        _enrollments.Verify(client => client.GetEnrollmentByIdAsync(elsewhere.Id), Times.Never);
    }

    /// <summary>When their own enrollments cannot be read, the offer stands as everybody reads it.</summary>
    [Fact]
    public void EnrollmentsThatCannotBeRead_LeaveTheOfferReadable()
    {
        SignIn();
        Offering("Onsite");
        _enrollments.Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>())).ThrowsAsync(ApiExceptions.Unreachable());

        var (list, _) = Open();

        ReadsFull(list);
    }

    /// <summary>
    /// The place held is one date. When another date has no room, the reason is read in the dialog and the page then
    /// offers the waiting list. Any other refusal leaves the enrollment on offer.
    /// </summary>
    [Theory]
    [InlineData("TrainingSession.SeatsExhausted", true)]
    [InlineData("TrainingSession.CommitmentConflict", false)]
    public void ARefusal_SaysWhy_AndLeavesAConsistentPage(string code, bool full)
    {
        SignIn();
        var session = Offering("Onsite");
        Holding(session.Id);
        _enrollments.Setup(client => client.EnrollInTrainingSessionAsync(It.IsAny<EnrollInTrainingSessionHttpRequest>()))
            .ThrowsAsync(Refusal(code, "The reason."));
        var (list, dialogs) = Open();

        list.Find(".th-offered-enroll").Click();
        dialogs.WaitForElement(".th-enroll-confirm").Click();

        dialogs.WaitForAssertion(() => dialogs.Find(".th-enroll-error").TextContent.Trim().Should().Be("The reason."));
        dialogs.FindAll(".th-enroll-held-place").Should().HaveCount(full ? 0 : 1, "a full room releases nothing to enroll with");
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == "Cancel").Click();
        list.WaitForAssertion(() => _sessions.Verify(
            client => client.GetOfferedSessionsByTrainingAsync(TrainingId, 1, It.IsAny<int?>()), Times.Exactly(2)));
        if (full)
        {
            list.WaitForAssertion(() => ReadsFull(list));
        }
        else
        {
            list.WaitForAssertion(() => list.FindAll(".th-offered-enroll").Should().ContainSingle());
            list.FindAll(".th-offered-full, .th-waiting-list").Should().BeEmpty();
        }
    }

    /// <summary>When the time to answer ran out while the page stayed open, the page reads the offer again and opens nothing.</summary>
    [Fact]
    public void APlaceLostWhileThePageStayedOpen_IsNoLongerOffered()
    {
        SignIn();
        var session = Offering("Onsite");
        Holding(session.Id);
        var (list, dialogs) = Open();
        list.FindAll(".th-offered-enroll").Should().ContainSingle();

        _missed.MakeUps[0].ConfirmBy = DateTimeOffset.UtcNow.AddSeconds(-1);
        list.Find(".th-offered-enroll").Click();

        list.WaitForAssertion(() => ReadsFull(list));
        dialogs.FindAll(".th-enroll-confirm").Should().BeEmpty();
    }

    /// <summary>The offer read again first and answered last never replaces the one read after it.</summary>
    [Fact]
    public async Task AnEarlierOfferArrivingLast_IsIgnored()
    {
        SignIn();
        var session = Offering("Onsite");
        Holding(session.Id);
        var (list, dialogs) = Open();
        var earlier = new TaskCompletionSource<PagedHttpResponseOfOfferedSessionHttpResponse>();
        var later = OfferedSessionSamples.Offered("Onsite", onsiteLeft: 4);
        _sessions.SetupSequence(client => client.GetOfferedSessionsByTrainingAsync(TrainingId, 1, It.IsAny<int?>()))
            .Returns(earlier.Task)
            .ReturnsAsync(new PagedHttpResponseOfOfferedSessionHttpResponse { Items = [later], TotalCount = 1, TotalPages = 1 });

        for (var closed = 0; closed < 2; closed++)
        {
            list.Find(".th-offered-enroll").Click();
            dialogs.WaitForElement(".th-enroll-held-place");
            dialogs.FindAll("button").Single(button => button.TextContent.Trim() == "Cancel").Click();
            dialogs.WaitForAssertion(() => dialogs.FindAll(".th-enroll-held-place").Should().BeEmpty());
        }

        list.WaitForAssertion(() => list.Find(".th-offered-onsite").TextContent.Trim().Should().Be("Seats left on site: 4"));
        await list.InvokeAsync(() => earlier.SetResult(new PagedHttpResponseOfOfferedSessionHttpResponse { Items = [], TotalPages = 1 }));

        list.Find(".th-offered-onsite").TextContent.Trim().Should().Be("Seats left on site: 4");
    }

    /// <summary>A transfer is a road to a seat too, so the session that holds their place is among the alternatives.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATransfer_ListsAFullSessionOnlyWhenItHoldsTheirPlace(bool held)
    {
        SignIn();
        var session = Offering("Onsite");
        Holding(held ? session.Id : Guid.CreateVersion7());
        var source = AnEnrollment(TrainingId);
        source.AgreedPrice = session.Price;

        var (list, dialogs) = Open(source);

        list.FindAll(".th-offered-session").Should().HaveCount(held ? 1 : 0);
        list.FindAll(".th-offered-sessions-none").Should().HaveCount(held ? 0 : 1);
        if (held)
        {
            list.Find(".th-offered-enroll").Click();
            dialogs.WaitForAssertion(() => dialogs.FindAll(".th-enroll-held-place").Should().ContainSingle());
        }
    }

    private static void ReadsFull(IRenderedComponent<OfferedSessions> list)
    {
        list.Find(".th-offered-full").TextContent.Trim().Should().Be("Full");
        list.Find(".th-offered-onsite").TextContent.Trim().Should().Be("On site: Full");
        list.FindAll(".th-waiting-list").Should().ContainSingle();
        list.FindAll(".th-offered-enroll").Should().BeEmpty();
    }

    private void SignIn()
    {
        var authorization = AddAuthorization();
        authorization.SetAuthorized("toto");
        authorization.SetPolicies(SessionPolicies.Member);
    }

    private (IRenderedComponent<OfferedSessions> List, IRenderedComponent<MudDialogProvider> Dialogs) Open(EnrollmentHttpResponse? source = null)
    {
        var dialogs = Render<MudDialogProvider>();
        var list = Render<OfferedSessions>(parameters => parameters
            .Add(component => component.TrainingId, TrainingId)
            .Add(component => component.TransferFrom, source));
        list.WaitForAssertion(() => list.FindAll(".mud-skeleton").Should().BeEmpty());

        return (list, dialogs);
    }

    private OfferedSessionHttpResponse Offering(string mode, Guid? id = null, int seatsLeft = 0)
    {
        var session = OfferedSessionSamples.Offered(mode, seatsLeft);
        session.Id = id ?? session.Id;
        _sessions.Setup(client => client.GetOfferedSessionsByTrainingAsync(TrainingId, 1, It.IsAny<int?>()))
            .ReturnsAsync(new PagedHttpResponseOfOfferedSessionHttpResponse { Items = [session], TotalCount = 1, TotalPages = 1 });

        return session;
    }

    private void Holding(Guid sessionId, string status = "Proposed", string? seat = "Onsite", int minutesLeft = 60)
    {
        _missed.MakeUps =
        [
            new MakeUpHttpResponse
            {
                Id = Guid.CreateVersion7(),
                Status = status,
                Seat = seat,
                ConfirmBy = DateTimeOffset.UtcNow.AddMinutes(minutesLeft),
                Class = new MakeUpClassHttpResponse { TrainingSessionId = sessionId }
            }
        ];
        _enrollments.Setup(client => client.GetEnrollmentByIdAsync(_missed.Id)).ReturnsAsync(_missed);
    }

    // The list carries no make-up: only an enrollment read in full does.
    private void Mine(params EnrollmentHttpResponse[] enrollments) =>
        _enrollments.Setup(client => client.GetMineAsync(1, 100)).ReturnsAsync(APage(1, enrollments));

    private static PagedHttpResponseOfEnrollmentHttpResponse APage(int pages, params EnrollmentHttpResponse[] enrollments) => new()
    {
        TotalPages = pages,
        Items =
        [
            .. enrollments.Select(enrollment => new EnrollmentHttpResponse
            {
                Id = enrollment.Id, Status = enrollment.Status, Session = enrollment.Session
            })
        ]
    };

    private static EnrollmentHttpResponse AnEnrollment(Guid training)
    {
        var start = DateTimeOffset.UtcNow.AddDays(-10);

        return new EnrollmentHttpResponse
        {
            Id = Guid.CreateVersion7(),
            TrainingSessionId = Guid.CreateVersion7(),
            Status = "Confirmed",
            Seat = "Onsite",
            Session = new EnrollmentSessionHttpResponse
            {
                TrainingId = training,
                Occurrences = [new EnrollmentOccurrenceHttpResponse { Id = Guid.CreateVersion7(), StartsAt = start, EndsAt = start.AddHours(3) }]
            }
        };
    }

    private static ApiException<ProblemDetails> Refusal(string code, string reason)
    {
        var refusal = ApiExceptions.Refused(400, reason);
        refusal.Result.AdditionalProperties["domainErrors"] =
            JsonSerializer.SerializeToElement(new[] { new { errorCode = code, errorMessage = reason } });

        return refusal;
    }

    private void NothingPrivateWasRead()
    {
        _enrollments.Verify(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()), Times.Never);
        _enrollments.Verify(client => client.GetEnrollmentByIdAsync(It.IsAny<Guid>()), Times.Never);
    }
}
