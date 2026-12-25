using System.Globalization;
using AwesomeAssertions;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Account;
using TrainingHub.Blazor.Client.Pages.Administration;
using TrainingHub.Blazor.Client.Pages.Sessions;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>
/// Practical needs on both sides: a participant shares them from their enrollments, and whoever
/// organizes or teaches the classes reads them beside the schedule (ADR 0202).
/// </summary>
public sealed class AccommodationTests : ComponentTest
{
    private static readonly DateTimeOffset Start = new(2030, 3, 25, 8, 0, 0, TimeSpan.Zero);

    private readonly Mock<IEnrollmentClient> _enrollments = new();
    private readonly Mock<ITrainerReplacementClient> _trainer = new();
    private readonly Mock<ITrainerReplacementAdministrationClient> _admin = new();
    private readonly Guid _sessionId = Guid.CreateVersion7();

    /// <summary>Registers the clients both sides use.</summary>
    public AccommodationTests()
    {
        Services.AddSingleton(_enrollments.Object);
        Services.AddSingleton(_trainer.Object);
        Services.AddSingleton(_admin.Object);
    }

    /// <summary>
    /// AC-ENR-65. The participant is told what is shared, with whom and until when, and nothing leaves
    /// before they choose and agree. There is nowhere to write why.
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="first">The first need, in words.</param>
    /// <param name="readers">Who reads the request.</param>
    /// <param name="consent">What the participant agrees to.</param>
    [Theory]
    [InlineData("en", "Step-free access", "a replacement trainer for the classes they teach", "I agree to share these needs")]
    [InlineData("fr", "Accès sans marche", "un formateur remplaçant pour les séances qu’il donne", "J’accepte de partager ces besoins")]
    [InlineData("ru", "Вход и аудитория без ступенек", "заменяющий преподаватель (только для своих занятий)", "сообщить им об этом")]
    public async Task AFirstRequest_NeedsAChoiceAndAnAgreement(string culture, string first, string readers, string consent)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var enrollment = AnEnrollment();
            Listing(enrollment);
            var dialogs = Render<MudDialogProvider>();
            var page = Render<Enrollments>();
            page.FindAll(".th-enrollment-withdraw-accommodations").Should().BeEmpty();

            await page.InvokeAsync(() => page.Find(".th-enrollment-ask-accommodations").Click());

            dialogs.WaitForAssertion(() => dialogs.FindAll(".th-accommodation-need").Should().HaveCount(5));
            dialogs.Find(".th-accommodation-need").TextContent.Trim().Should().Be(first);
            dialogs.Find(".th-accommodation-shared").TextContent.Should().Contain(readers);
            dialogs.Find(".th-accommodation-consent").TextContent.Should().Contain(consent);
            dialogs.FindAll("textarea, input[type=text]").Should().BeEmpty("nobody is asked why");
            Sending(dialogs).Should().BeFalse("nothing is chosen");
            Tick(dialogs, ".th-accommodation-ExtraBreaks", true);
            Tick(dialogs, ".th-accommodation-StepFreeAccess", true);
            Tick(dialogs, ".th-accommodation-LargePrint", true);
            Tick(dialogs, ".th-accommodation-LargePrint", false);
            Sending(dialogs).Should().BeFalse("they have not agreed yet");
            Tick(dialogs, ".th-accommodation-consent", true);

            await dialogs.InvokeAsync(() => dialogs.Find(".th-accommodation-send").Click());

            _enrollments.Verify(client => client.RequestAccommodationsAsync(enrollment.Id,
                It.Is<RequestAccommodationsHttpRequest>(request => request.Consent
                    && request.Needs.SequenceEqual(new[] { "StepFreeAccess", "ExtraBreaks" }))), Times.Once);
            page.WaitForAssertion(() => _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Exactly(2)));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>A change starts from what is shared and asks for the agreement again. A refusal stays in the dialog.</summary>
    /// <param name="status">The refusal, 0 when the API is out of reach.</param>
    /// <param name="message">What the participant reads.</param>
    [Theory]
    [InlineData(409, "This enrollment has ended.")]
    [InlineData(0, "Your request could not be sent. Try again in a moment.")]
    public async Task AChangeRefused_KeepsTheDialogOpen(int status, string message)
    {
        var enrollment = AnEnrollment("LargePrint", "SomethingNewer");
        Listing(enrollment);
        _enrollments.Setup(client => client.RequestAccommodationsAsync(enrollment.Id, It.IsAny<RequestAccommodationsHttpRequest>()))
            .ThrowsAsync(status == 0 ? ApiExceptions.Unreachable() : ApiExceptions.RefusedWithDomainErrors(status, message));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.Find(".th-enrollment-accommodations").TextContent.Should().Contain("Large print, Another need");

        await page.InvokeAsync(() => page.Find(".th-enrollment-ask-accommodations").Click());
        dialogs.WaitForAssertion(() => dialogs.Find(".th-accommodation-LargePrint input").HasAttribute("checked").Should().BeTrue());
        dialogs.Find(".th-accommodation-consent input").HasAttribute("checked").Should().BeFalse("each change is a new agreement");
        Sending(dialogs).Should().BeFalse();
        Tick(dialogs, ".th-accommodation-consent", true);
        await dialogs.InvokeAsync(() => dialogs.Find(".th-accommodation-send").Click());

        dialogs.WaitForAssertion(() => dialogs.Find(".th-accommodation-error").TextContent.Should().Contain(message));
        Sending(dialogs).Should().BeTrue("they can try again");
        await dialogs.InvokeAsync(() => dialogs.Find(".th-accommodation-cancel").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-accommodation-need").Should().BeEmpty());
        _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Once);
    }

    /// <summary>AC-ENR-67. Withdrawing asks first, then deletes and reads the enrollments again.</summary>
    /// <param name="confirmed">Whether the participant confirms.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Withdrawing_DeletesOnceConfirmed(bool confirmed)
    {
        var enrollment = AnEnrollment("ExtraBreaks");
        Listing(enrollment);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();

        await page.InvokeAsync(() => page.Find(".th-enrollment-withdraw-accommodations").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Your request will be deleted"));
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == (confirmed ? "Withdraw my accommodation request" : "Cancel")).Click();

        page.WaitForAssertion(() => _enrollments.Verify(client => client.DeleteAccommodationRequestAsync(enrollment.Id),
            confirmed ? Times.Once() : Times.Never()));
        if (confirmed)
        {
            page.WaitForAssertion(() => Shown().Should().Contain(shown => shown.Message == "Your accommodation request is deleted."));
        }
    }

    /// <summary>
    /// Nothing is asked where no class is left or the session is gone. A class awaiting its date still
    /// is one.
    /// </summary>
    /// <param name="status">The enrollment's status.</param>
    /// <param name="session">The session's status.</param>
    /// <param name="active">Whether a class is scheduled ahead.</param>
    /// <param name="awaits">Whether a class awaits a new date.</param>
    /// <param name="offered">Whether the participant can ask.</param>
    [Theory]
    [InlineData("Confirmed", "Published", true, false, true)]
    [InlineData("Confirmed", "Published", false, true, true)]
    [InlineData("Confirmed", "Published", false, false, false)]
    [InlineData("Confirmed", "Completed", false, false, false)]
    [InlineData("Withdrawn", "Published", true, false, false)]
    public void Asking_IsOfferedWhileAClassIsLeft(string status, string session, bool active, bool awaits, bool offered)
    {
        var enrollment = AnEnrollment();
        (enrollment.Status, enrollment.Session!.Status, enrollment.IsActive, enrollment.AwaitsNewDates) = (status, session, active, awaits);
        Listing(enrollment);

        Render<Enrollments>().FindAll(".th-enrollment-ask-accommodations").Should().HaveCount(offered ? 1 : 0);
    }

    /// <summary>
    /// ENR-86. With nothing left but classes missed on break there is nothing to ask for, and a request
    /// already made can still be withdrawn.
    /// </summary>
    /// <param name="missed">Whether the class left is missed on break.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Asking_WaitsForTheReturn_WhenEveryClassLeftIsMissed(bool missed)
    {
        var enrollment = AnEnrollment("LargePrint");
        enrollment.Session!.Occurrences.Single().OnBreak = missed;
        Listing(enrollment);

        var page = Render<Enrollments>();

        page.FindAll(".th-enrollment-ask-accommodations").Should().HaveCount(missed ? 0 : 1);
        page.FindAll(".th-enrollment-withdraw-accommodations").Should().ContainSingle();
    }

    /// <summary>
    /// AC-ENR-66, AC-ENR-69. The organizers open the list themselves, see each class and its seat, and
    /// what a change of place asks them to check. The schedule alone names no need.
    /// </summary>
    /// <param name="administration">Whether the administration reads.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Requests_AreReadBesideTheSchedule_OnDemand(bool administration)
    {
        Reading(administration, Slot(requests: 2, toCheck: 1), Slot());
        Answering(administration, 1, APage(1, 2, ARequest("Ada", "Lovelace", "StepFreeAccess"), ARequest(null, null, "LargePrint")));
        Answering(administration, 2, APage(2, 1));
        var page = Open(administration);

        page.FindAll(".th-accommodations-to-check").Should().ContainSingle().Which.TextContent.Should().Contain("Requests to check: 1.");
        page.Markup.Should().NotContain("Step-free access");
        page.Find(".th-accommodations-toggle").GetAttribute("aria-expanded").Should().Be("false");

        await page.InvokeAsync(() => page.Find(".th-accommodations-toggle").Click());

        page.WaitForAssertion(() => page.FindAll(".th-accommodation-request").Should().HaveCount(2));
        page.FindAll(".th-accommodation-participant").Select(name => name.TextContent.Trim()).Should().Equal("Ada Lovelace", "A member");
        page.FindAll(".th-accommodation-needs").Select(need => need.TextContent.Trim()).Should().Equal("Step-free access", "Large print");
        page.Find(".th-accommodation-since").TextContent.Should().Contain(SessionTimes.Day(Start.AddDays(-7)));
        var classes = page.FindAll(".th-accommodation-class").Take(2).Select(line => line.TextContent.Trim()).ToArray();
        classes[0].Should().Contain(SessionTimes.Time(Start)).And.EndWith("(On site)");
        classes[1].Should().StartWith("Awaiting a new date").And.EndWith("(Remote)");
        page.FindAll(".th-accommodation-moved").Should().HaveCount(2, "one class of each request changed place");

        // The last page emptied while it was asked for, so the one before it is read.
        await page.InvokeAsync(() => page.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));
        page.WaitForAssertion(() => page.FindAll(".th-accommodation-request").Should().HaveCount(2));
        await page.InvokeAsync(() => page.Find(".th-accommodations-toggle").Click());
        page.FindAll(".th-accommodation-request").Should().BeEmpty();
    }

    /// <summary>The list says when it could not be read, tries again, and says when nothing is left.</summary>
    [Fact]
    public async Task Requests_ThatCannotBeRead_OfferARetry()
    {
        Reading(false, Slot(requests: 1));
        _trainer.SetupSequence(client => client.GetAccommodationRequestsAsync(_sessionId, 1, 10))
            .ThrowsAsync(ApiExceptions.Unreachable()).ReturnsAsync(APage(1, 0));
        var page = Open(false);

        await page.InvokeAsync(() => page.Find(".th-accommodations-toggle").Click());
        page.WaitForAssertion(() => page.Find(".th-accommodations-error").TextContent.Should().Contain("could not be loaded"));
        await page.InvokeAsync(() => page.Find(".th-accommodations-retry").Click());

        page.WaitForAssertion(() => page.Find(".th-accommodations-empty").TextContent.Should().Contain("No request is open"));
    }

    /// <summary>A schedule without a request shows nothing about them.</summary>
    [Fact]
    public void AScheduleWithoutRequests_SaysNothingOfThem()
    {
        Reading(false, Slot());

        var page = Open(false);

        page.FindAll(".th-accommodations").Should().BeEmpty();
        page.FindAll(".th-accommodations-to-check").Should().BeEmpty();
        _trainer.Verify(client => client.GetAccommodationRequestsAsync(It.IsAny<Guid>(), It.IsAny<int?>(), It.IsAny<int?>()), Times.Never);
    }

    /// <summary>AC-NOT-45. Whoever moves a class is told beforehand that some requests depend on its place.</summary>
    /// <param name="requests">How many requests the class has.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task ChoosingANewPlace_RecallsTheRequests(int requests)
    {
        Reading(false, Slot(requests));
        var dialogs = Render<MudDialogProvider>();
        var page = Open(false);

        await page.InvokeAsync(() => page.Find(".th-change-venue").Click());

        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-venue-cancel").Should().ContainSingle());
        dialogs.FindAll(".th-venue-accommodations").Select(note => note.TextContent.Trim()).Should().Equal(requests == 0
            ? []
            : ["Accommodation requests for this class: 3. Read them before you choose the new place."]);
    }

    private static void Tick(IRenderedComponent<MudDialogProvider> dialogs, string box, bool value) =>
        dialogs.Find($"{box} input").Change(value);

    private static bool Sending(IRenderedComponent<MudDialogProvider> dialogs) =>
        !dialogs.Find(".th-accommodation-send").HasAttribute("disabled");

    private void Listing(EnrollmentHttpResponse enrollment) =>
        _enrollments.Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(new PagedHttpResponseOfEnrollmentHttpResponse { Items = [enrollment], Page = 1, TotalPages = 1, TotalCount = 1 });

    private IRenderedComponent<IComponent> Open(bool administration) =>
        administration ? Render<ReplacementAdministration>() : Render<TrainerReplacements>();

    private void Reading(bool administration, params ReplacementSlotHttpResponse[] slots)
    {
        var page = new PagedHttpResponseOfReplacementSessionHttpResponse
        {
            Page = 1,
            TotalPages = 1,
            Items = [new ReplacementSessionHttpResponse { TrainingSessionId = _sessionId, Title = "Test", Slots = [.. slots] }]
        };
        if (administration)
        {
            _admin.Setup(client => client.GetReplacementSessionsForAdministrationAsync(1, 10)).ReturnsAsync(page);
        }
        else
        {
            _trainer.Setup(client => client.GetReplacementSessionsAsync(1, 10)).ReturnsAsync(page);
        }
    }

    private void Answering(bool administration, int number, PagedHttpResponseOfAccommodationRequestHttpResponse page)
    {
        if (administration)
        {
            _admin.Setup(client => client.GetAccommodationRequestsForAdministrationAsync(_sessionId, number, 10)).ReturnsAsync(page);
        }
        else
        {
            _trainer.Setup(client => client.GetAccommodationRequestsAsync(_sessionId, number, 10)).ReturnsAsync(page);
        }
    }

    private static PagedHttpResponseOfAccommodationRequestHttpResponse APage(
        int number, int pages, params AccommodationRequestHttpResponse[] requests) => new()
        {
            Items = [.. requests],
            Page = number,
            TotalPages = pages
        };

    private static AccommodationRequestHttpResponse ARequest(string? firstname, string? lastname, string need) => new()
    {
        EnrollmentId = Guid.CreateVersion7(),
        Firstname = firstname,
        Lastname = lastname,
        Needs = [need],
        RequestedAt = Start.AddDays(-7),
        Classes =
        [
            new AccommodatedOccurrenceHttpResponse
            {
                OccurrenceId = Guid.CreateVersion7(), StartsAt = Start, EndsAt = Start.AddHours(2), Seat = "Onsite", PlaceChanged = true
            },
            new AccommodatedOccurrenceHttpResponse
            {
                OccurrenceId = Guid.CreateVersion7(), StartsAt = Start.AddDays(1), EndsAt = Start.AddDays(1).AddHours(2),
                Seat = "Remote", AwaitsNewDate = true
            }
        ]
    };

    private static ReplacementSlotHttpResponse Slot(int requests = 0, int toCheck = 0) => new()
    {
        OccurrenceId = Guid.CreateVersion7(),
        StartsAt = Start,
        EndsAt = Start.AddHours(2),
        CanChangeVenue = true,
        AccommodationRequests = requests,
        AccommodationsToCheck = toCheck
    };

    private static EnrollmentHttpResponse AnEnrollment(params string[] needs) => new()
    {
        Id = Guid.CreateVersion7(),
        TrainingSessionId = Guid.CreateVersion7(),
        Status = "Confirmed",
        Seat = "Onsite",
        EnrolledAt = Start.AddDays(-30),
        IsActive = true,
        AgreedPrice = new TrainingSessionPriceHttpResponse { AmountExcludingVat = 10, VatRate = 21 },
        Accommodations = needs.Length == 0 ? null : new OwnAccommodationsHttpResponse { Needs = [.. needs], ConsentedAt = Start.AddDays(-7) },
        Session = new EnrollmentSessionHttpResponse
        {
            Id = Guid.CreateVersion7(),
            TrainingId = Guid.CreateVersion7(),
            TrainingTitle = "Practical DDD",
            TrainingIsOnOffer = true,
            Status = "Published",
            Mode = "Onsite",
            Occurrences =
            [
                new EnrollmentOccurrenceHttpResponse
                {
                    Id = Guid.CreateVersion7(), StartsAt = Start, EndsAt = Start.AddHours(2), Seat = "Onsite",
                    SeatChangesUntil = Start.AddHours(-48)
                }
            ]
        }
    };
}
