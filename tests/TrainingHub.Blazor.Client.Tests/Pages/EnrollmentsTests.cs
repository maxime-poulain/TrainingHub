using System.Globalization;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Authorization;
using TrainingHub.Blazor.Client.Infrastructure;
using TrainingHub.Blazor.Client.Pages.Account;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Pages;

/// <summary>
/// A member's own enrollments: what each is for, where it stands, the way out of a session not
/// yet begun (ADR 0128), and the seat of each day where the session offers both (ADR 0142).
/// </summary>
public sealed class EnrollmentsTests : ComponentTest
{
    private readonly Mock<IEnrollmentClient> _enrollments = new();

    /// <summary>AC-ENR-57. The member sees both schedules before confirming the chosen offer.</summary>
    [Theory]
    [InlineData("en", "Confirm transfer", null)]
    [InlineData("en", "Confirm transfer", "The offer has changed.")]
    [InlineData("fr", "Confirmer le transfert", null)]
    [InlineData("ru", "Подтвердить перевод", null)]
    public void Transfer_ReviewsBothSchedulesAndSendsOnlyTheSelectedOffer(string culture, string confirmation, string? refusal)
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var authorization = AddAuthorization();
            authorization.SetAuthorized("Ada");
            authorization.SetPolicies(SessionPolicies.Member);
            var training = Guid.CreateVersion7();
            var original = AnEnrollment(training, "Event storming");
            original.CanTransfer = true;
            original.AgreedPrice.AmountExcludingVat = 19.99;
            Listing(original);
            var sessions = new Mock<IOfferedSessionClient>();
            var same = OfferedSessionSamples.Offered("Onsite", 2);
            same.Id = original.TrainingSessionId;
            var expensive = OfferedSessionSamples.Offered("Onsite", 2);
            expensive.Price.AmountExcludingVat = 20.00;
            var destination = OfferedSessionSamples.Offered("Remote", null);
            destination.OfferRevision = "reviewed";
            destination.Price.AmountExcludingVat = 19.99;
            sessions.Setup(client => client.GetOfferedSessionsByTrainingAsync(training, 1, 20))
                .ReturnsAsync(new PagedHttpResponseOfOfferedSessionHttpResponse { Items = [same, expensive], TotalPages = 2 });
            sessions.Setup(client => client.GetOfferedSessionsByTrainingAsync(training, 2, 20))
                .ReturnsAsync(new PagedHttpResponseOfOfferedSessionHttpResponse { Items = [destination], TotalPages = 2 });
            Services.AddSingleton(sessions.Object);
            _enrollments.Setup(client => client.GetSessionPrerequisitesAsync(destination.Id))
                .ReturnsAsync(new SessionPrerequisitesHttpResponse { Text = "Basic SQL.", Reference = "read" });
            var dialogs = Render<MudDialogProvider>();
            var page = Render<Enrollments>();
            page.Find(".th-enrollment-transfer").Click();
            page.WaitForAssertion(() => page.FindAll(".th-offered-session").Should().ContainSingle());
            page.Find(".th-offered-enroll").Click();
            dialogs.WaitForAssertion(() => dialogs.Find(".th-enroll-confirm").TextContent.Trim().Should().Be(confirmation));
            dialogs.FindAll(".th-transfer-before").Should().ContainSingle();
            dialogs.FindAll(".th-enroll-occurrence").Should().ContainSingle();
            _enrollments.Verify(client => client.EnrollInTrainingSessionAsync(It.IsAny<EnrollInTrainingSessionHttpRequest>()), Times.Never);

            if (refusal is not null)
            {
                _enrollments.Setup(client => client.EnrollInTrainingSessionAsync(It.IsAny<EnrollInTrainingSessionHttpRequest>()))
                    .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(409, refusal));
            }

            dialogs.Find(".th-prerequisites input[type=checkbox]").Change(true);
            dialogs.Find(".th-enroll-confirm").Click();
            page.WaitForAssertion(() => _enrollments.Verify(client => client.EnrollInTrainingSessionAsync(
                It.Is<EnrollInTrainingSessionHttpRequest>(request => request.TransferFromEnrollmentId == original.Id
                    && request.TrainingSessionId == destination.Id && request.Seat == "Remote" && request.ReviewedOffer == "reviewed"
                    && request.PrerequisitesReference == "read")), Times.Once));
            if (refusal is not null)
            {
                dialogs.WaitForAssertion(() => dialogs.Find(".th-enroll-error").TextContent.Should().Contain(refusal));
                page.FindAll(".th-enrollment-transfer").Should().ContainSingle();
                _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Once);
            }
            else
            {
                page.WaitForAssertion(() => page.FindAll(".th-offered-session").Should().BeEmpty());
                _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Exactly(2));
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>A calendar link reads the selected enrollment directly, even deep in the history.</summary>
    [Fact]
    public void TheCalendarOpensOnlyTheChosenEnrollment()
    {
        var enrollment = AnEnrollment(Guid.CreateVersion7(), "Practical DDD");
        _enrollments.Setup(client => client.GetEnrollmentByIdAsync(enrollment.Id)).ReturnsAsync(enrollment);

        var page = Render<Enrollments>(parameters => parameters.Add(component => component.EnrollmentId, enrollment.Id));

        page.Find(".th-enrollment-title").TextContent.Trim().Should().Be("Practical DDD");
        page.Find(".th-enrollment-calendar").GetAttribute("href").Should().Be("/account/calendar");
        page.FindAll(".th-enrollments-pages").Should().BeEmpty();
        _enrollments.Verify(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()), Times.Never);
    }

    /// <summary>Only enrollments that could have attendance evidence link to a statement.</summary>
    [Theory]
    [InlineData("Confirmed", true)]
    [InlineData("Excluded", true)]
    [InlineData("Left", true)]
    [InlineData("Canceled", true)]
    [InlineData("Refused", false)]
    [InlineData("Withdrawn", false)]
    public void StatementLinkUsesTheEnrollmentId(string status, bool linked)
    {
        var enrollment = AnEnrollment(Guid.CreateVersion7(), "Event storming", status: status);
        Listing(enrollment);

        var page = Render<Enrollments>();

        var link = page.FindAll(".th-enrollment-statement").SingleOrDefault();
        (link?.GetAttribute("href")).Should().Be(linked ? $"/account/enrollments/{enrollment.Id}/statement" : null);
    }

    /// <summary>Registers the enrollment client.</summary>
    public EnrollmentsTests()
    {
        Services.AddSingleton(_enrollments.Object);
        Services.AddSingleton(new Mock<IMakeUpClient>().Object);
    }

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
        page.FindAll(".th-enrollment-leave").Should().BeEmpty();
    }

    /// <summary>
    /// A training renamed since keeps the title the member enrolled under, still a link while the
    /// training is on offer, and says its present name underneath in the member's language
    /// (ENR-50, ADR 0185).
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="presentName">What the line under the title says.</param>
    [Theory]
    [InlineData("en", "Now called “Advanced DDD”.")]
    [InlineData("fr", "Désormais intitulée « Advanced DDD ».")]
    [InlineData("ru", "Теперь называется «Advanced DDD».")]
    public void ATrainingRenamedSince_KeepsTheTitleEnrolledUnder_AndSaysItsPresentName(string culture, string presentName)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var enrollment = AnEnrollmentTakenAs("Practical DDD", nowCalled: "Advanced DDD");
            Listing(enrollment);

            var page = Render<Enrollments>();

            page.WaitForAssertion(() => page.Find("a.th-enrollment-title").TextContent.Trim().Should().Be("Practical DDD"));
            page.Find("a.th-enrollment-title").GetAttribute("href").Should().Be($"/catalog/{enrollment.Session!.TrainingId}");
            page.Find(".th-enrollment-renamed").TextContent.Trim().Should().Be(presentName);
            page.FindAll(".th-enrollment-title-gone, .th-enrollment-training-deleted").Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// A title whose capitals alone changed is the same name to the catalog, so the list says
    /// nothing of a rename.
    /// </summary>
    [Fact]
    public void ATitleWhoseCapitalsAloneChanged_IsNotARename()
    {
        Listing(AnEnrollmentTakenAs("Practical DDD", nowCalled: "PRACTICAL DDD"));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-title").TextContent.Trim().Should().Be("Practical DDD"));
        page.FindAll(".th-enrollment-renamed").Should().BeEmpty();
    }

    /// <summary>
    /// A training its owner deleted since keeps the title enrolled under, struck through, with the
    /// word that says so beside it in the member's language, the session's days still there and
    /// nothing to open in the catalog (ENR-50, ADR 0185).
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="word">The word beside the struck title.</param>
    [Theory]
    [InlineData("en", "Canceled")]
    [InlineData("fr", "Annulée")]
    [InlineData("ru", "Отменён")]
    public void ATrainingDeletedSince_KeepsItsTitleStruckThrough_AndSaysSo(string culture, string word)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            Listing(AnEnrollmentTakenAs("Practical DDD", nowCalled: null, onOffer: false));

            var page = Render<Enrollments>();

            page.WaitForAssertion(() => page.Find("del.th-enrollment-title-gone").TextContent.Trim().Should().Be("Practical DDD"));
            page.Find(".th-enrollment-training-deleted").TextContent.Trim().Should().Be(word);
            page.FindAll(".th-enrollment-training a, .th-enrollment-renamed").Should().BeEmpty();
            page.FindAll(".th-enrollment-day").Should().ContainSingle();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// The word beside a deleted training is said of the training, not of the seat: a session with
    /// seats taken outlives its training, so the enrollment's own status still reads as it was
    /// (ENR-50, ADR 0185).
    /// </summary>
    [Fact]
    public void ATrainingDeletedSince_LeavesTheEnrollmentsOwnStatusAsItWas()
    {
        Listing(AnEnrollmentTakenAs("Practical DDD", nowCalled: null, onOffer: false));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-training-deleted").TextContent.Trim().Should().Be("Canceled"));
        page.Find(".th-enrollment-status").TextContent.Trim().Should().Be("Confirmed");
    }

    /// <summary>
    /// A training off the catalog that nobody withholds, because its trainer unpublished it or the
    /// administration released it, keeps its title and offers no link: the list opens nothing a
    /// visitor could not open, and puts no word beside the title (ENR-50, ADR 0187).
    /// </summary>
    /// <param name="presentTitle">What the catalog calls the training now.</param>
    /// <param name="renamed">Whether the list says the training's present name.</param>
    [Theory]
    [InlineData("Practical DDD", false)]
    [InlineData("Advanced DDD", true)]
    public void ATrainingOffTheCatalog_KeepsItsTitle_WithoutALink(string presentTitle, bool renamed)
    {
        Listing(AnEnrollmentTakenAs("Practical DDD", nowCalled: presentTitle, onOffer: false));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find("span.th-enrollment-title").TextContent.Trim().Should().Be("Practical DDD"));
        page.FindAll(".th-enrollment-training a, .th-enrollment-title-gone, .th-enrollment-training-deleted, .th-enrollment-training-withheld")
            .Should().BeEmpty();
        page.FindAll(".th-enrollment-renamed").Should().HaveCount(renamed ? 1 : 0);
    }

    /// <summary>
    /// A training the administration withholds keeps the title enrolled under as it was, neither
    /// struck through nor a link, with the word that says so beside it in the member's language.
    /// The session's days are still there and the enrollment's own status reads as it was: the
    /// word is said of the training, and the session still takes place (ENR-50, ADR 0187).
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="word">The word beside the title.</param>
    [Theory]
    [InlineData("en", "Withheld")]
    [InlineData("fr", "Bloquée")]
    [InlineData("ru", "Изъят")]
    public void ATrainingWithheld_KeepsItsTitleAsItWas_AndSaysSoBesideIt(string culture, string word)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            Listing(AnEnrollmentTakenAs("Practical DDD", nowCalled: "Practical DDD", onOffer: false, withheld: true));

            var page = Render<Enrollments>();

            page.WaitForAssertion(() => page.Find(".th-enrollment-training-withheld").TextContent.Trim().Should().Be(word));
            page.Find("span.th-enrollment-title").TextContent.Trim().Should().Be("Practical DDD");
            WordsOf(page.Find(".th-enrollment-training").TextContent).Should().Be($"Practical DDD {word}");
            page.FindAll(".th-enrollment-training a, .th-enrollment-title-gone, .th-enrollment-training-deleted, .th-enrollment-renamed")
                .Should().BeEmpty();
            page.FindAll(".th-enrollment-day").Should().ContainSingle();
            page.FindAll(".th-enrollment-withdraw").Should().ContainSingle();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// The word beside a withheld training is said of the training, not of the seat: whatever
    /// became of the enrollment, its own status still reads as it was (ENR-50, ADR 0187).
    /// </summary>
    /// <param name="status">Where the enrollment stands.</param>
    [Theory]
    [InlineData("Confirmed")]
    [InlineData("Withdrawn")]
    [InlineData("Refused")]
    public void ATrainingWithheld_LeavesTheEnrollmentsOwnStatusAsItWas(string status)
    {
        var enrollment = AnEnrollmentTakenAs("Practical DDD", nowCalled: "Practical DDD", onOffer: false, withheld: true);
        enrollment.Status = status;
        enrollment.IsActive = status == "Confirmed";
        Listing(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-training-withheld").TextContent.Trim().Should().Be("Withheld"));
        page.Find(".th-enrollment-status").TextContent.Trim().Should().Be(status);
    }

    /// <summary>
    /// A withheld training renamed since says both: the word beside the title enrolled under, and
    /// its present name underneath (ENR-50).
    /// </summary>
    [Fact]
    public void ATrainingWithheldAndRenamedSince_SaysBoth()
    {
        Listing(AnEnrollmentTakenAs("Practical DDD", nowCalled: "Advanced DDD", onOffer: false, withheld: true));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-training-withheld").TextContent.Trim().Should().Be("Withheld"));
        page.Find("span.th-enrollment-title").TextContent.Trim().Should().Be("Practical DDD");
        page.Find(".th-enrollment-renamed").TextContent.Trim().Should().Be("Now called “Advanced DDD”.");
    }

    /// <summary>
    /// An enrollment taken before titles were kept reads what the catalog calls the training now,
    /// as a link while it is on offer and as plain text once it is not (ENR-50).
    /// </summary>
    /// <param name="onOffer">Whether the training is on offer.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnEnrollmentThatKeptNoTitle_ReadsTheCatalogsPresentOne(bool onOffer)
    {
        Listing(AnEnrollmentTakenAs(null, nowCalled: "Event storming", onOffer: onOffer));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-title").TextContent.Trim().Should().Be("Event storming"));
        page.FindAll(".th-enrollment-training a").Should().HaveCount(onOffer ? 1 : 0);
        page.FindAll(".th-enrollment-renamed, .th-enrollment-title-gone, .th-enrollment-training-deleted").Should().BeEmpty();
    }

    /// <summary>
    /// An enrollment that kept no title, of a training the catalog no longer holds, falls back on a
    /// neutral label beside the session's days, in the member's language: no title is borrowed
    /// from anywhere else (ENR-50).
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="label">The neutral label.</param>
    [Theory]
    [InlineData("en", "A training no longer offered")]
    [InlineData("fr", "Une formation qui n'est plus proposée")]
    [InlineData("ru", "Тренинг больше не предлагается")]
    public void AnEnrollmentThatKeptNoTitle_OfADeletedTraining_FallsBackOnANeutralLabel(string culture, string label)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            Listing(AnEnrollmentTakenAs(null, nowCalled: null, onOffer: false));

            var page = Render<Enrollments>();

            page.WaitForAssertion(() => page.Find(".th-enrollment-training").TextContent.Trim().Should().Be(label));
            page.FindAll(".th-enrollment-title, .th-enrollment-training-deleted, .th-enrollment-training a").Should().BeEmpty();
            page.FindAll(".th-enrollment-day").Should().ContainSingle();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// An enrollment whose session could not be read still says the title enrolled under, as plain
    /// text: nothing is known of the training, so nothing is struck through or linked. One that
    /// kept no title falls back on the neutral label.
    /// </summary>
    /// <param name="agreedTitle">The title the enrollment kept, if any.</param>
    /// <param name="shown">What the training cell reads.</param>
    [Theory]
    [InlineData("Practical DDD", "Practical DDD")]
    [InlineData(null, "A training no longer offered")]
    public void AnEnrollmentWithoutItsSession_SaysTheTitleItKept(string? agreedTitle, string shown)
    {
        Listing(AnEnrollmentTakenAs(agreedTitle, nowCalled: "Event storming", sessionRead: false));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-training").TextContent.Trim().Should().Be(shown));
        page.FindAll(".th-enrollment-training a, .th-enrollment-title-gone, .th-enrollment-training-deleted, .th-enrollment-renamed")
            .Should().BeEmpty();
    }

    /// <summary>
    /// The member reads back what they declared and when; an enrollment without a declaration says
    /// nothing about one (ENR-93).
    /// </summary>
    [Fact]
    public void AnEnrollment_ShowsTheDeclarationItsMemberMade_AndNoneWhereNoneWas()
    {
        var declared = AnEnrollmentTakenAs("Practical DDD", nowCalled: "Practical DDD");
        declared.ConfirmedPrerequisites = "Basic SQL.";
        declared.PrerequisitesConfirmedAt = new DateTimeOffset(2027, 1, 14, 9, 0, 0, TimeSpan.Zero);
        Listing(declared, AnEnrollmentTakenAs("Event storming", nowCalled: "Event storming"));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-prerequisites").Should().ContainSingle());
        page.Find(".th-enrollment-prerequisites summary").TextContent
            .Should().Be($"Prerequisites you confirmed on {SessionTimes.Day(declared.PrerequisitesConfirmedAt.Value)}");
        page.Find(".th-enrollment-prerequisites .th-prerequisites-text").TextContent.Should().Be("Basic SQL.");
    }

    /// <summary>
    /// Two enrollments on the same days, in trainings deleted since, are told apart by the titles
    /// each was taken under: the case the kept title exists for.
    /// </summary>
    [Fact]
    public void TwoEnrollmentsOfDeletedTrainings_AreToldApartByTheirOwnTitles()
    {
        Listing(
            AnEnrollmentTakenAs("Practical DDD", nowCalled: null, onOffer: false),
            AnEnrollmentTakenAs("Event storming", nowCalled: null, onOffer: false));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-title-gone").Select(title => title.TextContent.Trim())
            .Should().Equal("Practical DDD", "Event storming"));
    }

    /// <summary>A confirmed history entry never claims attendance or offers access after the last end.</summary>
    [Theory]
    [InlineData("Published", "en", "Session over")]
    [InlineData("Published", "fr", "Session passée")]
    [InlineData("Published", "ru", "Сессия завершилась")]
    [InlineData("Completed", "en", "Session over")]
    public void AnInactiveConfirmation_ShowsTheEndWithoutOfferingAccess(string status, string culture, string label)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var enrollment = AnEnrollment(Guid.CreateVersion7(), "Event storming", sessionStatus: status,
                access: new SessionAccessHttpResponse { RemoteUrl = "https://meet.example.com/old" });
            enrollment.IsActive = false;
            Listing(enrollment);

            var page = Render<Enrollments>();

            page.WaitForAssertion(() => page.Find(".th-enrollment-status").TextContent.Trim().Should().Be(label));
            page.FindAll(".th-enrollment-access").Should().BeEmpty();
            page.FindAll(".th-enrollment-withdraw").Should().BeEmpty();
            page.FindAll(".th-enrollment-day-change").Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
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
        page.FindAll(".th-enrollment-refund").Should().BeEmpty();
    }

    /// <summary>The server supplies the amount owed to this participant, including VAT.</summary>
    [Theory]
    [InlineData("en", "You are owed a full refund of 544.50 € including VAT.")]
    [InlineData("fr", "Un remboursement intégral de 544,50 € TVAC vous est dû.")]
    [InlineData("ru", "Вам полагается полный возврат в размере 544,50 € с НДС.")]
    public void ACanceledEnrollment_ShowsTheFullRefundDueInTheMembersLanguage(string language, string refund)
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUiCulture = CultureInfo.CurrentUICulture;
        var culture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        try
        {
            var canceled = AnEnrollment(Guid.CreateVersion7(), "Event storming", sessionStatus: "Canceled", cause: "Other", status: "Canceled");
            canceled.CanceledAt = DateTimeOffset.UtcNow;
            canceled.FullRefundDue = 544.50;
            var withdrawn = AnEnrollment(Guid.CreateVersion7(), "Domain modeling", sessionStatus: "Canceled", cause: "Other", status: "Withdrawn");
            Listing(canceled, withdrawn);

            var page = Render<Enrollments>();

            page.FindAll(".th-enrollment-refund").Should().ContainSingle().Which.TextContent.Trim().Should().Be(refund);
            page.FindAll(".th-enrollment-canceled-on").Should().ContainSingle();
            page.FindAll(".th-enrollment-withdraw, .th-enrollment-contact").Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }

    /// <summary>Show the prorated amount separately from an unresolved interruption.</summary>
    [Theory]
    [InlineData("en", "You are owed a partial refund of 33.34 € including VAT.", "confirm how much instruction")]
    [InlineData("fr", "Un remboursement partiel de 33,34 € TVAC vous est dû.", "en attente de confirmation")]
    [InlineData("ru", "Вам полагается частичный возврат в размере 33,34 € с НДС.", "подтвердить количество")]
    public void PartialAndPendingRefunds_AreDistinctInTheMembersLanguage(string language, string refund, string pending)
    {
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUiCulture = CultureInfo.CurrentUICulture;
        var culture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        try
        {
            var completed = AnEnrollment(Guid.CreateVersion7(), "Design", sessionStatus: "Completed");
            completed.PartialRefundDue = 33.34;
            var canceled = AnEnrollment(Guid.CreateVersion7(), "Databases", sessionStatus: "Canceled", status: "Canceled");
            canceled.RefundPending = true;
            Listing(completed, canceled);

            var page = Render<Enrollments>();

            page.FindAll(".th-enrollment-refund").Should().ContainSingle().Which.TextContent.Trim().Should().Be(refund);
            page.Find(".th-enrollment-refund-pending").TextContent.Should().Contain(pending).And.NotContain("€");
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }

    /// <summary>A later cancellation cannot overwrite an exclusion or turn pending into zero.</summary>
    [Theory]
    [InlineData("en", "Excluded", "Your refund amount is pending confirmation.", "775.00 €")]
    [InlineData("fr", "Exclue", "Le montant de votre remboursement reste à confirmer.", "775,00 €")]
    [InlineData("ru", "Исключение", "Сумма возврата ожидает подтверждения.", "775,00 €")]
    public void Exclusion_ShowsTheProratedRefundOrPending(string language, string label, string pending, string due)
    {
        var previous = CultureInfo.CurrentCulture;
        var previousUi = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        try
        {
            var first = AnEnrollment(Guid.CreateVersion7(), "Design", sessionStatus: "Canceled", status: "Excluded");
            first.ExcludedAt = new DateTimeOffset(2027, 5, 6, 9, 30, 0, TimeSpan.Zero);
            first.ExclusionRefundDue = 775;
            first.SignatureDeadline = first.ExcludedAt.Value.AddDays(31);
            first.CanPayExclusionRefund = language == "en";
            var second = AnEnrollment(Guid.CreateVersion7(), "Analysis", status: "Excluded", sessionRead: false);
            Listing(first, second);

            var page = Render<Enrollments>();

            page.FindAll(".th-enrollment-status").Select(chip => chip.TextContent.Trim()).Should().Equal(label, label);
            var refunds = page.FindAll(".th-enrollment-refund");
            refunds[0].TextContent.Should().Contain(due);
            page.Find(".th-enrollment-payment").TextContent.Should().Contain(language switch
            {
                "en" => "authorized",
                "fr" => "reste due",
                _ => "остаётся"
            });
            refunds[1].TextContent.Trim().Should().Be(pending);
            page.FindAll(".th-enrollment-withdraw, .th-enrollment-contact, .th-enrollment-access").Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
            CultureInfo.CurrentUICulture = previousUi;
        }
    }

    /// <summary>
    /// FIN-02, FIN-24. An exclusion from a free session says it was free, whether or not its amount came
    /// through. A price with nothing left to refund prints no amount and claims no free session.
    /// </summary>
    [Theory]
    [InlineData(0, 0d, "This session was free. There is no amount to refund.")]
    [InlineData(0, null, "This session was free. There is no amount to refund.")]
    [InlineData(121, 0d, null)]
    public void Exclusion_WithNothingToRefund_PrintsNoAmount(double price, double? due, string? said)
    {
        var enrollment = AnEnrollment(Guid.CreateVersion7(), "Design", status: "Excluded");
        enrollment.ExcludedAt = DateTimeOffset.UtcNow.AddDays(-1);
        enrollment.AgreedPrice.AmountIncludingVat = price;
        enrollment.ExclusionRefundDue = due;
        Listing(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-exclusion").Should().ContainSingle());
        page.FindAll(".th-enrollment-refund").Select(line => line.TextContent.Trim())
            .Should().Equal(said is null ? [] : [said]);
        page.FindAll(".th-enrollment-payment").Should().BeEmpty();
    }

    /// <summary>A free session is distinct from a cancellation whose refund is still unknown.</summary>
    [Fact]
    public void AFreeSession_ShowsWhyThereIsNoMoneyToRefund()
    {
        var enrollment = AnEnrollment(Guid.CreateVersion7(), "Event storming", status: "Canceled", sessionRead: false);
        enrollment.AgreedPrice = new();
        enrollment.FullRefundDue = 0;
        Listing(enrollment);

        var page = Render<Enrollments>();

        page.Find(".th-enrollment-refund").TextContent.Trim().Should().Be("This session was free. There is no amount to refund.");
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
    /// An enrollment canceled with its session reads the day that happened, from the instant the
    /// enrollment itself keeps, so the date is there even when the session could not be read.
    /// </summary>
    [Fact]
    public void AnEnrollmentCanceledWithItsSession_ReadsTheDayItWasCanceled()
    {
        var canceledAt = new DateTimeOffset(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);
        var enrollment = AnEnrollment(Guid.CreateVersion7(), "Event storming", status: "Canceled", sessionRead: false);
        enrollment.CanceledAt = canceledAt;
        Listing(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-canceled-on").TextContent.Trim()
            .Should().Be($"Canceled on {SessionTimes.Day(canceledAt)}."));
    }

    /// <summary>
    /// An enrollment its session did not end says no day of cancellation: neither a confirmed one
    /// nor one its participant withdrew from.
    /// </summary>
    /// <param name="status">Where the enrollment stands.</param>
    [Theory]
    [InlineData("Confirmed")]
    [InlineData("Withdrawn")]
    public void AnEnrollmentItsSessionDidNotEnd_ReadsNoDayOfCancellation(string status)
    {
        Listing(AnEnrollment(Guid.CreateVersion7(), "Event storming", status: status));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-status").Should().ContainSingle());
        page.FindAll(".th-enrollment-canceled-on").Should().BeEmpty();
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

    /// <summary>The participant withdraws from a session in every language.</summary>
    [Theory]
    [InlineData("en", "Withdraw from this session?", "Withdraw")]
    [InlineData("fr", "Vous désinscrire de cette session ?", "Me désinscrire")]
    [InlineData("ru", "Отказаться от участия в сессии?", "Отказаться")]
    public async Task Withdrawing_NamesTheSessionAndTheAction(string culture, string question, string action)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            Listing(AnEnrollment(Guid.CreateVersion7(), "Project Management"));
            var dialogs = Render<MudDialogProvider>();
            var page = Render<Enrollments>();
            page.WaitForAssertion(() => page.Find(".th-enrollment-withdraw").TextContent.Trim().Should().Be(action));

            await page.InvokeAsync(() => page.Find(".th-enrollment-withdraw").Click());

            dialogs.WaitForAssertion(() => dialogs.Find(".mud-dialog-title").TextContent.Trim().Should().Be(question));
            dialogs.FindAll("button").Should().Contain(button => button.TextContent.Trim() == action);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// A question with two answers and the one with three open on the answer that changes nothing,
    /// so the Enter that opened them answers neither, and Escape closes them without sending
    /// anything (ADR 0216).
    /// </summary>
    /// <param name="action">The button that asks.</param>
    /// <param name="answers">How many answers the question offers.</param>
    [Theory]
    [InlineData(".th-enrollment-withdraw", 2)]
    [InlineData(".th-absence-change", 3)]
    public async Task AQuestion_OpensOnTheHarmlessAnswer_AndEscapeSendsNothing(string action, int answers)
    {
        Listing(AnEnrollment(Guid.CreateVersion7(), "Event storming"));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();

        await page.InvokeAsync(() => page.Find(action).Click());

        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog-actions button").Should().HaveCount(answers));
        dialogs.Find(".mud-dialog button").TextContent.Trim().Should().Be("Cancel");
        JSInterop.Invocations.Select(call => call.Identifier).Should()
            .Contain("mudElementRef.focusInitial").And.NotContain("mudElementRef.focusLast");

        await PressEscapeAsync(dialogs);

        dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog").Should().BeEmpty());
        _enrollments.Verify(client => client.WithdrawEnrollmentAsync(It.IsAny<Guid>(), It.IsAny<bool?>()), Times.Never);
        _enrollments.Verify(client => client.ReportAbsenceAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ReportAbsenceHttpRequest>()), Times.Never);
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

        page.WaitForAssertion(() => _enrollments.Verify(client => client.WithdrawEnrollmentAsync(enrollment.Id, false), Times.Once));
        page.WaitForAssertion(() => Shown().Should().Contain(snackbar => snackbar.Message == "You withdrew from the session."));
        _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Exactly(2));
    }

    /// <summary>
    /// Where the session offers both seats, each day says the one held and offers the other until
    /// the instant the API publishes for that day; the enrollment's seat then reads as varying.
    /// </summary>
    [Fact]
    public void AHybridSession_SaysEachDaysSeat_AndOffersTheOtherUntilItsDeadline()
    {
        var first = ADay(DateTimeOffset.UtcNow.AddDays(30), "Onsite");
        var second = ADay(DateTimeOffset.UtcNow.AddDays(31), "Remote");
        Listing(AHybridEnrollment(first, second));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day-seat").Select(seat => seat.TextContent.Trim())
            .Should().Equal("On site", "Remote"));
        page.FindAll(".th-enrollment-day-change").Select(change => change.TextContent.Trim())
            .Should().Equal("Follow remotely", "Come to the room");
        page.FindAll(".th-enrollment-day-deadline").Select(deadline => deadline.TextContent.Trim()).Should().Equal(
            $"You can change this seat until {SessionTimes.Day(first.SeatChangesUntil)} at {SessionTimes.Time(first.SeatChangesUntil)}.",
            $"You can change this seat until {SessionTimes.Day(second.SeatChangesUntil)} at {SessionTimes.Time(second.SeatChangesUntil)}.");
        page.FindAll(".th-enrollment-day-closed").Should().BeEmpty();
        page.FindAll(".th-enrollment-day-changed").Should().BeEmpty();
        page.Find(".th-enrollment-seat").TextContent.Trim().Should().Be("Varies by occurrence");
    }

    /// <summary>
    /// A day past its deadline and not yet begun says until when its seat could change, and offers
    /// nothing; days that share a seat read as that seat.
    /// </summary>
    [Fact]
    public void ADayPastItsDeadline_SaysUntilWhenItCouldChange_AndOffersNothing()
    {
        var day = ADay(DateTimeOffset.UtcNow.AddHours(24), "Remote");
        Listing(AHybridEnrollment(day));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-day-closed").TextContent.Trim().Should().Be(
            $"This seat could change until {SessionTimes.Day(day.SeatChangesUntil)} at {SessionTimes.Time(day.SeatChangesUntil)}."));
        page.FindAll(".th-enrollment-day-change").Should().BeEmpty();
        page.FindAll(".th-enrollment-day-deadline").Should().BeEmpty();
        page.Find(".th-enrollment-seat").TextContent.Trim().Should().Be("Remote");
    }

    /// <summary>
    /// ENR-63. A class held elsewhere gives its own address on its own line, and its participant may
    /// switch to remote until it starts, told that the way back closes earlier.
    /// </summary>
    /// <param name="venue">What the other place is called, or none.</param>
    /// <param name="address">How its address reads.</param>
    [Theory]
    [InlineData("The Annex", "The Annex — Rue Haute 5, 1000 Brussels")]
    [InlineData(null, "Rue Haute 5, 1000 Brussels")]
    public async Task AMovedClass_GivesItsOwnPlace_AndLetsItsParticipantFollowRemotely(string? venue, string address)
    {
        var usual = ADay(DateTimeOffset.UtcNow.AddDays(20), "Onsite");
        var moved = ADay(DateTimeOffset.UtcNow.AddHours(5), "Onsite");
        moved.SeatChangesUntil = moved.StartsAt;
        moved.VenueChanged = true;
        moved.Access = new SessionAccessHttpResponse
        {
            VenueName = venue,
            Street = "Rue Haute 5",
            PostalCode = "1000",
            City = "Brussels",
            OnsiteInstructions = "Ring twice."
        };
        var enrollment = AHybridEnrollment(moved, usual);
        Listing(enrollment);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day-place").Should().ContainSingle());
        page.Find(".th-enrollment-day-place").TextContent.Should().Contain(address).And.Contain("Ring twice.");

        await page.InvokeAsync(() => page.FindAll(".th-enrollment-day-change")[0].Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("until the class starts").And.Contain("48 hours"));
        await dialogs.InvokeAsync(() => dialogs.FindAll("button").Last(button => button.TextContent.Trim() == "Follow remotely").Click());

        page.WaitForAssertion(() => _enrollments.Verify(client => client.ChangeEnrollmentSeatAsync(enrollment.Id, moved.Id,
            It.Is<ChangeEnrollmentSeatHttpRequest>(request => request.Seat == "Remote")), Times.Once));
    }

    /// <summary>Canceling the travel warning leaves the remote seat intact.</summary>
    [Fact]
    public async Task TravelWarning_BackingOutKeepsTheRemoteSeat()
    {
        var day = ADay(DateTimeOffset.UtcNow.AddDays(30), "Remote");
        var enrollment = AHybridEnrollment(day);
        Listing(enrollment);
        _enrollments.Setup(client => client.ChangeEnrollmentSeatAsync(enrollment.Id, day.Id, It.IsAny<ChangeEnrollmentSeatHttpRequest>()))
            .ThrowsAsync(ApiExceptions.TravelWarning("current"));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day-change").Should().ContainSingle());

        await page.InvokeAsync(() => page.Find(".th-enrollment-day-change").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Come to the room"));
        dialogs.FindAll("button").Last(button => button.TextContent.Trim() == "Come to the room").Click();
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("15/60 min"));
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == "Go back").Click();

        dialogs.WaitForAssertion(() => dialogs.Markup.Should().NotContain("15/60 min"));
        _enrollments.Verify(client => client.ChangeEnrollmentSeatAsync(enrollment.Id, day.Id,
            It.IsAny<ChangeEnrollmentSeatHttpRequest>()), Times.Once);
        Shown().Should().BeEmpty();
    }

    /// <summary>A new date for a sitting already begun reopens neither withdrawal nor seat changes.</summary>
    [Fact]
    public void AnInterruptedDay_MovedIntoTheFuture_KeepsWithdrawalAndItsSeatClosed()
    {
        var day = ADay(DateTimeOffset.UtcNow.AddDays(10), "Remote");
        day.InterruptedStart = DateTimeOffset.UtcNow.AddDays(-1);
        day.SeatChangesUntil = day.InterruptedStart.Value.AddHours(-48);
        Listing(AHybridEnrollment(day));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day-seat").Should().ContainSingle());
        page.FindAll(".th-enrollment-withdraw, .th-enrollment-day-change").Should().BeEmpty();
    }

    /// <summary>
    /// A day postponed without a new date has no start left to reach: once its former slot has
    /// begun, that day says a new date is pending and the member still withdraws from the whole
    /// session while another day is to come, in every language (ENR-10, #309).
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="notice">What the postponed day says.</param>
    /// <param name="action">The name of the withdrawal.</param>
    [Theory]
    [InlineData("en", "Postponed, new date pending", "Withdraw")]
    [InlineData("fr", "Reporté, nouvelle date à convenir", "Me désinscrire")]
    [InlineData("ru", "Перенесено, дата уточняется", "Отказаться")]
    public void APostponedDay_PastItsFormerStart_LeavesWithdrawalOpen(string culture, string notice, string action)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            Listing(AnEnrollmentOver(
                APostponedDay(DateTimeOffset.UtcNow.AddHours(-1)), ADay(DateTimeOffset.UtcNow.AddDays(2), "Onsite")));

            var page = Render<Enrollments>();

            page.WaitForAssertion(() => page.FindAll(".th-enrollment-day").Should().HaveCount(2));
            var days = page.FindAll(".th-enrollment-day");
            days[0].TextContent.Should().Contain(notice);
            days[0].QuerySelectorAll(".th-enrollment-day-former").Should().ContainSingle();
            days[1].TextContent.Should().NotContain(notice);
            days[1].QuerySelectorAll(".th-enrollment-day-former").Should().BeEmpty();
            page.Find(".th-enrollment-status").ClassList.Should().Contain("mud-chip-color-success");
            page.FindAll(".th-enrollment-withdraw").Should().ContainSingle()
                .Which.TextContent.Trim().Should().Be(action);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// Beside a postponed day, withdrawal follows the first start of the days that still have one:
    /// offered before it, gone once it is reached.
    /// </summary>
    /// <param name="hoursToTheNextStart">How far ahead the next dated day starts; negative once it began.</param>
    /// <param name="offered">Whether withdrawal is offered.</param>
    [Theory]
    [InlineData(1, true)]
    [InlineData(-1, false)]
    public void BesideAPostponedDay_WithdrawalClosesWhenTheNextDayBegins(int hoursToTheNextStart, bool offered)
    {
        Listing(AnEnrollmentOver(
            APostponedDay(DateTimeOffset.UtcNow.AddDays(-2)),
            ADay(DateTimeOffset.UtcNow.AddHours(hoursToTheNextStart), "Onsite")));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day").Should().HaveCount(2));
        page.FindAll(".th-enrollment-withdraw").Should().HaveCount(offered ? 1 : 0);
    }

    /// <summary>
    /// CAN-09. A class called off reads apart from a postponed one: it is canceled with its cause,
    /// and while the enrollment goes on it says what is owed, unless the session is free (FIN-02).
    /// </summary>
    [Theory]
    [InlineData("Confirmed", 121, true)]
    [InlineData("Confirmed", 0, false)]
    [InlineData("Withdrawn", 121, false)]
    public void ACanceledClass_IsListedApartWithItsCause(string status, double price, bool owed)
    {
        var enrollment = AnEnrollmentOver(ADay(DateTimeOffset.UtcNow.AddDays(2), "Onsite"));
        enrollment.Status = status;
        enrollment.AgreedPrice.AmountIncludingVat = price;
        enrollment.Session!.CanceledOccurrences =
        [
            new EnrollmentCanceledOccurrenceHttpResponse
            {
                Id = Guid.CreateVersion7(), StartsAt = DateTimeOffset.UtcNow.AddDays(3), EndsAt = DateTimeOffset.UtcNow.AddDays(3).AddHours(2),
                Cause = "VenueUnavailable", CanceledAt = DateTimeOffset.UtcNow
            }
        ];
        Listing(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day-canceled").Should().ContainSingle());
        page.Find(".th-enrollment-day-canceled").TextContent.Should().Contain("Class canceled, with no replacement: ")
            .And.NotContain("new date pending");
        page.FindAll(".th-enrollment-day").Should().ContainSingle();
        page.FindAll(".th-enrollment-day-share").Should().HaveCount(owed ? 1 : 0);
    }

    /// <summary>
    /// While every day awaits a new date the seat is held with nothing to attend. The enrollment
    /// says that new dates are pending, each day reads as the former slot it is and never as an
    /// appointment, nothing tells how to get in, and the member still withdraws, even once the
    /// last former end is behind and in every language (ENR-52, ENR-53, #310).
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="status">What the enrollment says of itself.</param>
    /// <param name="former">How a former slot is worded.</param>
    /// <param name="notice">What a day awaiting its date says.</param>
    /// <param name="action">The name of the withdrawal.</param>
    [Theory]
    [InlineData("en", "New dates pending", "Was planned for {0}, {1} – {2}", "Postponed, new date pending", "Withdraw")]
    [InlineData("fr", "Nouvelles dates à convenir", "Était prévue le {0}, {1} – {2}", "Reporté, nouvelle date à convenir", "Me désinscrire")]
    [InlineData("ru", "Новые даты уточняются", "Было запланировано: {0}, {1} – {2}", "Перенесено, дата уточняется", "Отказаться")]
    public void EveryDayPostponed_SaysNewDatesArePending_AndLeavesWithdrawalOpen(
        string culture, string status, string former, string notice, string action)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var first = APostponedDay(DateTimeOffset.UtcNow.AddDays(-2));
            var second = APostponedDay(DateTimeOffset.UtcNow.AddDays(-1));
            Listing(AnEnrollmentAwaitingNewDates(first, second));

            var page = Render<Enrollments>();

            page.WaitForAssertion(() => page.Find(".th-enrollment-status").TextContent.Trim().Should().Be(status));
            page.Find(".th-enrollment-status").ClassList.Should().Contain("mud-chip-color-warning");
            page.FindAll(".th-enrollment-day-former").Select(day => day.TextContent.Trim()).Should().Equal(
                FormerSlot(former, first), FormerSlot(former, second));
            page.FindAll(".th-enrollment-day-pending").Select(day => day.TextContent.Trim()).Should().Equal(notice, notice);
            page.FindAll(".th-enrollment-access").Should().BeEmpty();
            page.FindAll(".th-enrollment-withdraw").Should().ContainSingle()
                .Which.TextContent.Trim().Should().Be(action);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// A seat that awaits new dates after a day was taught keeps its place and says so, and
    /// withdrawal stays closed: teaching began, whatever was postponed since (ENR-11, ENR-53).
    /// </summary>
    /// <param name="interrupted">Whether the day that began was interrupted and moved before it ended.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AwaitingNewDatesAfterTeachingBegan_KeepsWithdrawalClosed(bool interrupted)
    {
        var begun = ADay(DateTimeOffset.UtcNow.AddDays(-2), "Onsite");
        if (interrupted)
        {
            begun.InterruptedStart = begun.StartsAt;
            begun.StartsAt = DateTimeOffset.UtcNow.AddDays(-1);
            begun.EndsAt = begun.StartsAt.AddHours(3);
        }

        Listing(AnEnrollmentAwaitingNewDates(begun, APostponedDay(DateTimeOffset.UtcNow.AddDays(5))));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-status").TextContent.Trim().Should().Be("New dates pending"));
        page.FindAll(".th-enrollment-day-former").Should().ContainSingle();
        page.FindAll(".th-enrollment-withdraw").Should().BeEmpty();
    }

    /// <summary>
    /// Once a day has its new date it reads as an appointment again and the way in returns, while
    /// the day still undated beside it stays a former slot (ENR-54).
    /// </summary>
    [Fact]
    public void OnceADayHasItsNewDate_ItIsAnAppointmentAgain_WhileTheOtherStillAwaitsItsOwn()
    {
        var dated = ADay(DateTimeOffset.UtcNow.AddDays(9), "Onsite");
        var undated = APostponedDay(DateTimeOffset.UtcNow.AddDays(-3));
        var enrollment = AnEnrollment(Guid.CreateVersion7(), "Event storming", access: new SessionAccessHttpResponse
        {
            Street = "Rue Royale 12",
            PostalCode = "1000",
            City = "Brussels"
        });
        enrollment.Session!.Occurrences = [dated, undated];
        Listing(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-status").TextContent.Trim().Should().Be("Confirmed"));
        var days = page.FindAll(".th-enrollment-day");
        days[0].QuerySelector(".th-enrollment-day-time")!.TextContent.Trim().Should().Be(
            $"{SessionTimes.Day(dated.StartsAt)}, {SessionTimes.Time(dated.StartsAt)} – {SessionTimes.Time(dated.EndsAt)}");
        days[0].QuerySelectorAll(".th-enrollment-day-former, .th-enrollment-day-pending").Should().BeEmpty();
        days[0].QuerySelectorAll(".th-absence-change").Should().ContainSingle();
        days[1].QuerySelectorAll(".th-absence-change").Should().BeEmpty();
        days[1].QuerySelectorAll(".th-enrollment-day-former").Should().ContainSingle();
        days[1].QuerySelectorAll(".th-enrollment-day-pending").Should().ContainSingle();
        page.Find(".th-enrollment-place").TextContent.Trim().Should().Be("Rue Royale 12, 1000 Brussels");
        page.FindAll(".th-enrollment-withdraw").Should().ContainSingle();
    }

    /// <summary>
    /// A day awaiting a new date has no start to count a deadline back from: its seat is named,
    /// and the screen neither offers the other seat nor announces a deadline taken from the former
    /// slot, whether that slot's own deadline is ahead or behind. The day that kept its date keeps
    /// its choice (ENR-34, ENR-52).
    /// </summary>
    /// <param name="daysToTheFormerStart">How far ahead the former slot was due to start.</param>
    [Theory]
    [InlineData(10)]
    [InlineData(1)]
    public void ADayAwaitingADate_OffersNoOtherSeat_AndAnnouncesNoDeadline(int daysToTheFormerStart)
    {
        var undated = APostponedDay(DateTimeOffset.UtcNow.AddDays(daysToTheFormerStart));
        var dated = ADay(DateTimeOffset.UtcNow.AddDays(30), "Remote");
        Listing(AHybridEnrollment(undated, dated));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day-seat").Select(seat => seat.TextContent.Trim())
            .Should().Equal("On site", "Remote"));
        var days = page.FindAll(".th-enrollment-day");
        days[0].QuerySelectorAll(".th-enrollment-day-change, .th-enrollment-day-deadline, .th-enrollment-day-closed")
            .Should().BeEmpty();
        days[1].QuerySelectorAll(".th-enrollment-day-change").Should().ContainSingle()
            .Which.TextContent.Trim().Should().Be("Come to the room");
        days[1].QuerySelectorAll(".th-enrollment-day-deadline").Should().ContainSingle();
    }

    /// <summary>
    /// A day that began and was moved keeps withdrawal closed, whatever was postponed beside it
    /// (ENR-11).
    /// </summary>
    [Fact]
    public void AnInterruptedDay_BesideAPostponedOne_KeepsWithdrawalClosed()
    {
        var interrupted = ADay(DateTimeOffset.UtcNow.AddDays(4), "Onsite");
        interrupted.InterruptedStart = DateTimeOffset.UtcNow.AddDays(-1);
        Listing(AnEnrollmentOver(interrupted, APostponedDay(DateTimeOffset.UtcNow.AddHours(-1))));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day").Should().HaveCount(2));
        page.FindAll(".th-enrollment-withdraw").Should().BeEmpty();
    }

    /// <summary>
    /// A postponed day reopens nothing that is over: a canceled session and an enrollment already
    /// withdrawn offer no withdrawal. Its former slot stays one, with no new date left to wait for.
    /// </summary>
    /// <param name="sessionStatus">Where the session stands.</param>
    /// <param name="status">Where the enrollment stands.</param>
    [Theory]
    [InlineData("Canceled", "Canceled")]
    [InlineData("Published", "Withdrawn")]
    public void APostponedDay_ReopensNothingThatIsOver(string sessionStatus, string status)
    {
        var enrollment = AnEnrollment(
            Guid.CreateVersion7(), "Event storming", sessionStatus, sessionStatus == "Canceled" ? "TrainerUnavailable" : null, status);
        enrollment.Session!.Occurrences =
            [APostponedDay(DateTimeOffset.UtcNow.AddHours(-1)), ADay(DateTimeOffset.UtcNow.AddDays(2), "Onsite")];
        Listing(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day").Should().HaveCount(2));
        page.FindAll(".th-enrollment-withdraw").Should().BeEmpty();
        page.FindAll(".th-enrollment-day-former").Should().ContainSingle();
        page.FindAll(".th-enrollment-day-pending").Should().BeEmpty();
        page.Find(".th-enrollment-status").TextContent.Trim().Should().NotBe("New dates pending");
    }

    /// <summary>
    /// Past a postponed day's former start, confirming the withdrawal sends it once and reads the
    /// list again, which then shows the enrollment withdrawn and offers nothing more.
    /// </summary>
    [Fact]
    public async Task WithdrawingPastAPostponedDay_SendsTheWithdrawalOnce()
    {
        var enrollment = AnEnrollmentOver(
            APostponedDay(DateTimeOffset.UtcNow.AddHours(-1)), ADay(DateTimeOffset.UtcNow.AddDays(2), "Onsite"));
        var withdrawn = AnEnrollment(enrollment.Session!.TrainingId, "Event storming", status: "Withdrawn");
        withdrawn.Id = enrollment.Id;
        withdrawn.Session!.Occurrences = enrollment.Session.Occurrences;
        _enrollments.SetupSequence(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(APageOf(enrollment))
            .ReturnsAsync(APageOf(withdrawn));

        var page = await WithdrawFromTheOnlySessionAsync();

        page.WaitForAssertion(() => Shown().Should().Contain(snackbar => snackbar.Message == "You withdrew from the session."));
        _enrollments.Verify(client => client.WithdrawEnrollmentAsync(enrollment.Id, false), Times.Once);
        page.WaitForAssertion(() => _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Exactly(2)));
        page.WaitForAssertion(() => page.Find(".th-enrollment-status").TextContent.Trim().Should().Be("Withdrawn"));
        page.FindAll(".th-enrollment-withdraw").Should().BeEmpty();
    }

    /// <summary>
    /// FIN-29. The member reads what a withdrawal gives back before confirming it, and what they read goes with their
    /// answer. A page left open past the deadline promises nothing more.
    /// </summary>
    /// <param name="culture">The member's language.</param>
    /// <param name="amountDue">What the API says is due, in euros including VAT.</param>
    /// <param name="hoursToTheDeadline">When the refund ends, counted from now, or none without a date.</param>
    /// <param name="lostByTransfer">Whether an earlier change of session lost the refund.</param>
    /// <param name="refunded">Whether the member is told of a refund, and expects it.</param>
    /// <param name="expected">What the dialog says of it, with the day and the time of the deadline.</param>
    [Theory]
    [InlineData("en", 544.5, 24, false, true, "You will be owed a full refund of 544.50 € including VAT. You are refunded if you withdraw by {0} at {1}, Brussels time.")]
    [InlineData("fr", 544.5, 24, false, true, "Un remboursement intégral de 544,50 € TVAC vous sera dû. Vous êtes remboursé si vous vous désinscrivez au plus tard le {0} à {1}, heure de Bruxelles.")]
    [InlineData("ru", 544.5, 24, false, true, "Вам будет полагаться полный возврат в размере 544,50 € с НДС. Средства возвращаются, если отказаться не позднее {0}, {1} по брюссельскому времени.")]
    [InlineData("en", 544.5, null, false, true, "You will be owed a full refund of 544.50 € including VAT.")]
    [InlineData("en", 544.5, -1, false, false, "Nothing will be refunded. The refund deadline was {0} at {1}, Brussels time.")]
    [InlineData("en", null, -24, false, false, "Nothing will be refunded. The refund deadline was {0} at {1}, Brussels time.")]
    [InlineData("en", null, null, true, false, "Nothing will be refunded. You changed to this session after the refund deadline of the previous one.")]
    public async Task Withdrawing_StatesTheRefundBeforeConfirming_AndSendsWhatWasRead(
        string culture, double? amountDue, int? hoursToTheDeadline, bool lostByTransfer, bool refunded, string expected)
    {
        var (previous, previousUi) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            var deadline = hoursToTheDeadline is { } hours ? DateTimeOffset.UtcNow.AddHours(hours) : (DateTimeOffset?)null;
            var enrollment = AnEnrollmentOver(ADay(DateTimeOffset.UtcNow.AddDays(8), "Onsite"));
            enrollment.WithdrawalRefund = new WithdrawalRefundHttpResponse
            {
                AmountDue = amountDue,
                Deadline = deadline,
                LostByTransfer = lostByTransfer
            };
            Listing(enrollment);
            var dialogs = Render<MudDialogProvider>();
            var page = Render<Enrollments>();
            page.WaitForAssertion(() => page.FindAll(".th-enrollment-withdraw").Should().ContainSingle());

            await page.InvokeAsync(() => page.Find(".th-enrollment-withdraw").Click());
            dialogs.WaitForAssertion(() => dialogs.FindAll(".mud-dialog-content").Should().ContainSingle());

            dialogs.Find(".mud-dialog-content").TextContent.Trim().Should().EndWith(deadline is { } limit
                ? string.Format(CultureInfo.InvariantCulture, expected, SessionTimes.Day(limit), SessionTimes.DeadlineTime(limit))
                : expected);
            _enrollments.Verify(client => client.WithdrawEnrollmentAsync(It.IsAny<Guid>(), It.IsAny<bool?>()), Times.Never);
            dialogs.FindAll(".mud-dialog-actions button")[^1].Click();
            page.WaitForAssertion(() => _enrollments.Verify(client => client.WithdrawEnrollmentAsync(enrollment.Id, refunded), Times.Once));
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (previous, previousUi);
        }
    }

    /// <summary>FIN-27. A week that crosses the change of clocks reads an hour earlier, in Brussels time.</summary>
    [Fact]
    public async Task ADeadlineAcrossTheChangeOfClocks_IsReadInBrusselsTime()
    {
        var enrollment = AnEnrollmentOver(ADay(DateTimeOffset.UtcNow.AddDays(3), "Onsite"));
        var deadline = new DateTimeOffset(2027, 4, 1, 9, 0, 0, TimeSpan.FromHours(2)).AddHours(-7 * 24);
        enrollment.WithdrawalRefund = new WithdrawalRefundHttpResponse { Deadline = deadline };
        Listing(enrollment);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.FindAll(".th-enrollment-withdraw").Should().ContainSingle());

        await page.InvokeAsync(() => page.Find(".th-enrollment-withdraw").Click());

        dialogs.WaitForAssertion(() => dialogs.Find(".mud-dialog-content").TextContent
            .Should().Contain($"The refund deadline was {SessionTimes.Day(new DateTime(2027, 3, 25))} at ").And.Contain("8:00"));
    }

    /// <summary>A promise the server no longer keeps leaves the seat held, says why, and reads the list again (FIN-29).</summary>
    [Fact]
    public async Task ARefundNoLongerDue_KeepsTheSeat_AndReadsTheListAgain()
    {
        const string refusal = "The refund you were told of is no longer due. You still hold your seat.";
        var promised = AnEnrollmentOver(ADay(DateTimeOffset.UtcNow.AddDays(7).AddMinutes(1), "Onsite"));
        promised.WithdrawalRefund = new WithdrawalRefundHttpResponse { AmountDue = 544.5, Deadline = DateTimeOffset.UtcNow.AddMinutes(1) };
        Listing(promised);
        _enrollments.Setup(client => client.WithdrawEnrollmentAsync(promised.Id, true))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(409, refusal));

        var page = await WithdrawFromTheOnlySessionAsync();

        page.WaitForAssertion(() => Shown().Should().Contain(snackbar => snackbar.Message == refusal));
        page.WaitForAssertion(() => _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Exactly(2)));
        page.FindAll(".th-enrollment-withdraw").Should().ContainSingle();
    }

    /// <summary>Backing out of a withdrawal sends nothing and reads nothing again.</summary>
    [Fact]
    public async Task BackingOutOfAWithdrawal_SendsNothing()
    {
        Listing(AnEnrollmentOver(
            APostponedDay(DateTimeOffset.UtcNow.AddHours(-1)), ADay(DateTimeOffset.UtcNow.AddDays(2), "Onsite")));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.FindAll(".th-enrollment-withdraw").Should().ContainSingle());

        await page.InvokeAsync(() => page.Find(".th-enrollment-withdraw").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Withdraw from this session?"));
        dialogs.FindAll("button").Last(button => button.TextContent.Trim() == "Cancel").Click();

        dialogs.WaitForAssertion(() => dialogs.Markup.Should().NotContain("Withdraw from this session?"));
        _enrollments.Verify(client => client.WithdrawEnrollmentAsync(It.IsAny<Guid>(), It.IsAny<bool?>()), Times.Never);
        _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Once);
        page.FindAll(".th-enrollment-withdraw").Should().ContainSingle();
    }

    /// <summary>
    /// A session that begins while the confirmation is open refuses the withdrawal: the member reads
    /// the domain's sentence, and the list read again no longer offers a way out.
    /// </summary>
    [Fact]
    public async Task AWithdrawalTheSessionRefuses_SaysWhy_AndReadsTheListAgain()
    {
        var open = AnEnrollmentOver(
            APostponedDay(DateTimeOffset.UtcNow.AddDays(-2)), ADay(DateTimeOffset.UtcNow.AddHours(1), "Onsite"));
        var begun = AnEnrollmentOver(
            APostponedDay(DateTimeOffset.UtcNow.AddDays(-2)), ADay(DateTimeOffset.UtcNow.AddMinutes(-1), "Onsite"));
        begun.Id = open.Id;
        _enrollments.SetupSequence(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(APageOf(open))
            .ReturnsAsync(APageOf(begun));
        _enrollments.Setup(client => client.WithdrawEnrollmentAsync(open.Id, false)).ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(
            400, "The session has begun. An enrollment can no longer be withdrawn or refused."));

        var page = await WithdrawFromTheOnlySessionAsync();

        page.WaitForAssertion(() => Shown().Should().Contain(snackbar =>
            snackbar.Message == "The session has begun. An enrollment can no longer be withdrawn or refused."));
        page.WaitForAssertion(() => _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Exactly(2)));
        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day").Should().HaveCount(2));
        page.Find(".th-enrollment-status").TextContent.Trim().Should().Be("Confirmed");
        page.FindAll(".th-enrollment-withdraw").Should().BeEmpty();
        _enrollments.Verify(client => client.WithdrawEnrollmentAsync(open.Id, false), Times.Once);
    }

    /// <summary>Only the classes still to come appear in the confirmation. Backing out changes nothing.</summary>
    [Fact]
    public async Task LeavingPreviewsOnlyAffectedClassesAndCancelSendsNothing()
    {
        var next = ADay(DateTimeOffset.UtcNow.AddDays(3), "Onsite");
        var pending = APostponedDay(DateTimeOffset.UtcNow.AddDays(-1));
        next.AffectedByDeparture = true;
        pending.AffectedByDeparture = true;
        var enrollment = AnEnrollmentOver(ADay(DateTimeOffset.UtcNow.AddDays(-3), "Onsite"), pending, next);
        enrollment.CanLeave = true;
        Listing(enrollment);

        var (page, dialogs) = await OpenDepartureAsync();

        dialogs.Markup.Should().Contain("Event storming");
        dialogs.FindAll(".th-leave-day").Should().ContainSingle().Which.TextContent.Should()
            .Contain(SessionTimes.Day(next.StartsAt)).And.Contain(SessionTimes.Time(next.StartsAt));
        dialogs.Find(".th-leave-pending").TextContent.Should()
            .Contain(SessionTimes.Day(pending.StartsAt)).And.Contain("New date pending.");
        dialogs.Find(".th-leave-cancel").Click();

        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-leave-confirm").Should().BeEmpty());
        _enrollments.Verify(client => client.LeaveEnrollmentAsync(It.IsAny<Guid>()), Times.Never);
        _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Once);
        page.FindAll(".th-enrollment-leave").Should().ContainSingle();
    }

    /// <summary>While waiting for new dates after teaching began, the member can leave permanently.</summary>
    [Theory]
    [InlineData("en", "Leave session", "Left voluntarily")]
    [InlineData("fr", "Quitter la session", "Départ volontaire")]
    [InlineData("ru", "Покинуть сессию", "Добровольный выход")]
    public async Task LeavingWhileNewDatesArePendingKeepsTheDepartureTime(string culture, string action, string status)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var pending = APostponedDay(DateTimeOffset.UtcNow.AddDays(2));
            pending.AffectedByDeparture = true;
            var open = AnEnrollmentAwaitingNewDates(ADay(DateTimeOffset.UtcNow.AddDays(-2), "Onsite"), pending);
            open.CanLeave = true;
            var left = AnEnrollment(open.Session!.TrainingId, "Event storming", status: "Left");
            var instant = new DateTimeOffset(2027, 2, 1, 23, 45, 0, TimeSpan.Zero);
            left.Id = open.Id;
            left.LeftAt = instant;
            _enrollments.SetupSequence(client => client.GetMineAsync(1, null))
                .ReturnsAsync(APageOf(open))
                .ReturnsAsync(APageOf(left));

            var (page, dialogs) = await OpenDepartureAsync();
            dialogs.Find(".th-leave-confirm").TextContent.Trim().Should().Be(action);
            dialogs.Find(".th-leave-confirm").Click();

            page.WaitForAssertion(() => page.Find(".th-enrollment-status").TextContent.Trim().Should().Be(status));
            page.Find(".th-enrollment-left").TextContent.Should().Contain(SessionTimes.Day(instant))
                .And.Contain(SessionTimes.Time(instant));
            page.FindAll(".th-enrollment-leave, .th-enrollment-withdraw, .th-enrollment-access").Should().BeEmpty();
            _enrollments.Verify(client => client.LeaveEnrollmentAsync(open.Id), Times.Once);
            _enrollments.Verify(client => client.WithdrawEnrollmentAsync(It.IsAny<Guid>(), It.IsAny<bool?>()), Times.Never);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>A competing decision while the dialog was open prevents departure. Show the refusal and the new state.</summary>
    [Theory]
    [InlineData("Canceled", "Canceled", "Session canceled")]
    [InlineData("Published", "Excluded", "Excluded")]
    public async Task AStaleDepartureShowsTheRefusalAndRefreshesTheEnrollment(
        string sessionStatus, string enrollmentStatus, string expectedLabel)
    {
        var open = AnEnrollmentOver(ADay(DateTimeOffset.UtcNow.AddMinutes(-10), "Onsite"));
        open.CanLeave = true;
        var ended = AnEnrollment(open.Session!.TrainingId, "Event storming", sessionStatus, status: enrollmentStatus);
        ended.Id = open.Id;
        _enrollments.SetupSequence(client => client.GetMineAsync(1, null))
            .ReturnsAsync(APageOf(open))
            .ReturnsAsync(APageOf(ended));
        _enrollments.Setup(client => client.LeaveEnrollmentAsync(open.Id))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(409, "This enrollment has already ended."));

        var (page, dialogs) = await OpenDepartureAsync();
        dialogs.FindAll(".th-leave-day, .th-leave-pending").Should().BeEmpty();
        dialogs.Find(".th-leave-confirm").Click();

        page.WaitForAssertion(() => Shown().Should().Contain(message => message.Message == "This enrollment has already ended."));
        page.WaitForAssertion(() => page.Find(".th-enrollment-status").TextContent.Should().Contain(expectedLabel));
        page.FindAll(".th-enrollment-leave, .th-enrollment-withdraw").Should().BeEmpty();
        _enrollments.Verify(client => client.LeaveEnrollmentAsync(open.Id), Times.Once);
    }

    /// <summary>A lost response leaves the outcome unknown until the list is read again. Do not retry.</summary>
    [Fact]
    public async Task AnUnconfirmedDepartureRereadsTheListWithoutSubmittingAgain()
    {
        var open = AnEnrollmentOver(ADay(DateTimeOffset.UtcNow.AddMinutes(-10), "Onsite"));
        open.AgreedTitle = null;
        open.Session!.TrainingTitle = null;
        open.Session.TrainingIsOnOffer = false;
        open.CanLeave = true;
        Listing(open);
        _enrollments.Setup(client => client.LeaveEnrollmentAsync(open.Id)).ThrowsAsync(ApiExceptions.Unreachable());

        var (page, dialogs) = await OpenDepartureAsync();
        dialogs.Markup.Should().Contain("A training no longer offered");
        dialogs.Find(".th-leave-confirm").Click();

        page.WaitForAssertion(() => Shown().Should().Contain(message =>
            message.Message == "We could not confirm your departure. Check your enrollment before trying again."));
        page.WaitForAssertion(() => _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Exactly(2)));
        _enrollments.Verify(client => client.LeaveEnrollmentAsync(open.Id), Times.Once);
    }

    /// <summary>A day already begun says its seat alone: nothing about it can change anymore.</summary>
    [Fact]
    public void ADayAlreadyBegun_SaysItsSeatAlone()
    {
        Listing(AHybridEnrollment(ADay(DateTimeOffset.UtcNow.AddHours(-1), "Onsite")));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-day-seat").TextContent.Trim().Should().Be("On site"));
        page.FindAll(".th-enrollment-day-change").Should().BeEmpty();
        page.FindAll(".th-enrollment-day-deadline").Should().BeEmpty();
        page.FindAll(".th-enrollment-day-closed").Should().BeEmpty();
    }

    /// <summary>
    /// A seat is a choice by day only where the session offers both and the enrollment still takes
    /// part: a session with one kind of seat, an enrollment withdrawn and a session canceled read
    /// the seat enrolled in, and no day offers another.
    /// </summary>
    /// <param name="mode">How the session is delivered.</param>
    /// <param name="status">Where the enrollment stands.</param>
    /// <param name="sessionStatus">Where the session stands.</param>
    [Theory]
    [InlineData("Onsite", "Confirmed", "Published")]
    [InlineData("Hybrid", "Withdrawn", "Published")]
    [InlineData("Hybrid", "Canceled", "Canceled")]
    public void WithoutAChoiceByDay_TheSeatEnrolledInIsAllThereIs(string mode, string status, string sessionStatus)
    {
        var enrollment = AnEnrollment(Guid.CreateVersion7(), "Event storming", sessionStatus: sessionStatus, status: status);
        enrollment.Session!.Mode = mode;
        Listing(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-seat").TextContent.Trim().Should().Be("On site"));
        page.FindAll(".th-enrollment-day-seat").Should().BeEmpty();
        page.FindAll(".th-enrollment-day-change").Should().BeEmpty();
    }

    /// <summary>An enrollment whose session could not be read still says the seat enrolled in.</summary>
    [Fact]
    public void AnEnrollmentWithoutItsSession_StillSaysItsSeat()
    {
        Listing(AnEnrollment(Guid.CreateVersion7(), "Event storming", sessionRead: false));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-seat").TextContent.Trim().Should().Be("On site"));
    }

    /// <summary>
    /// Changing a day's seat asks first, saying what becomes of the room's seat, then sends the
    /// other seat for that day alone and reads the list again.
    /// </summary>
    /// <param name="held">The seat held for the day.</param>
    /// <param name="question">What the member is asked.</param>
    /// <param name="consequence">How the explanation begins once the day is named.</param>
    /// <param name="action">The name of the change, on the day and in the dialog.</param>
    /// <param name="sent">The seat the API is asked for.</param>
    [Theory]
    [InlineData("Onsite", "Follow this occurrence remotely?", "your seat in the room is given back to the session", "Follow remotely", "Remote")]
    [InlineData("Remote", "Come to the room for this occurrence?", "a seat in the room is taken for you, if one is still free", "Come to the room", "Onsite")]
    public async Task ChangingADaysSeat_AsksFirst_ThenSendsTheOtherSeat(
        string held, string question, string consequence, string action, string sent)
    {
        var day = ADay(DateTimeOffset.UtcNow.AddDays(30), held);
        var enrollment = AHybridEnrollment(day);
        Listing(enrollment);
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.Find(".th-enrollment-day-change").TextContent.Trim().Should().Be(action));

        await page.InvokeAsync(() => page.Find(".th-enrollment-day-change").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain(question));
        dialogs.Markup.Should().Contain($"On {SessionTimes.Day(day.StartsAt)} at {SessionTimes.Time(day.StartsAt)}, {consequence}");
        dialogs.Markup.Should().Contain($"until {SessionTimes.Day(day.SeatChangesUntil)} at {SessionTimes.Time(day.SeatChangesUntil)}");
        dialogs.FindAll("button").Last(button => button.TextContent.Trim() == action).Click();

        page.WaitForAssertion(() => _enrollments.Verify(
            client => client.ChangeEnrollmentSeatAsync(
                enrollment.Id, day.Id, It.Is<ChangeEnrollmentSeatHttpRequest>(request => request.Seat == sent)),
            Times.Once));
        page.WaitForAssertion(() => Shown().Should().Contain(
            snackbar => snackbar.Message == $"Your seat has changed for the occurrence on {SessionTimes.Day(day.StartsAt)} at {SessionTimes.Time(day.StartsAt)}."));
        _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Exactly(2));
    }

    /// <summary>Backing out of a change sends nothing.</summary>
    [Fact]
    public async Task BackingOutOfAChange_SendsNothing()
    {
        Listing(AHybridEnrollment(ADay(DateTimeOffset.UtcNow.AddDays(30), "Onsite")));
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day-change").Should().ContainSingle());

        await page.InvokeAsync(() => page.Find(".th-enrollment-day-change").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Follow this occurrence remotely?"));
        dialogs.FindAll("button").Last(button => button.TextContent.Trim() == "Cancel").Click();

        dialogs.WaitForAssertion(() => dialogs.Markup.Should().NotContain("Follow this occurrence remotely?"));
        _enrollments.Verify(
            client => client.ChangeEnrollmentSeatAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ChangeEnrollmentSeatHttpRequest>()),
            Times.Never);
        _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Once);
    }

    /// <summary>
    /// A change the session refuses says why in the domain's sentence, such as a room already full
    /// that day, and the list is read again to show what stands.
    /// </summary>
    [Fact]
    public async Task AChangeTheSessionRefuses_SaysWhy_AndReadsTheListAgain()
    {
        Listing(AHybridEnrollment(ADay(DateTimeOffset.UtcNow.AddDays(30), "Remote")));
        Changing().ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(409, "The room is full for that occurrence."));

        var page = await ChangeTheOnlyDayAsync("Come to the room");

        page.WaitForAssertion(() => Shown().Should().Contain(snackbar => snackbar.Message == "The room is full for that occurrence."));
        page.WaitForAssertion(() => _enrollments.Verify(client => client.GetMineAsync(1, null), Times.Exactly(2)));
    }

    /// <summary>A change that never reached the API says so in one sentence.</summary>
    [Fact]
    public async Task AChangeThatCouldNotBeSent_SaysSo()
    {
        Listing(AHybridEnrollment(ADay(DateTimeOffset.UtcNow.AddDays(30), "Onsite")));
        Changing().ThrowsAsync(new HttpRequestException("down"));

        var page = await ChangeTheOnlyDayAsync("Follow remotely");

        page.WaitForAssertion(() => Shown().Should().Contain(
            snackbar => snackbar.Message == "Your change of seat could not be sent. Try again in a moment."));
    }

    /// <summary>
    /// A day whose seat changed says when it last did, whatever came before.
    /// </summary>
    [Fact]
    public void ADayWhoseSeatChanged_SaysWhenItLastDid()
    {
        var day = ADay(DateTimeOffset.UtcNow.AddDays(30), "Onsite");
        var other = ADay(DateTimeOffset.UtcNow.AddDays(31), "Onsite");
        var enrollment = AHybridEnrollment(day, other);
        var last = DateTimeOffset.UtcNow.AddDays(-1);
        enrollment.SeatChanges =
        [
            new EnrollmentSeatChangeHttpResponse { TrainingOccurrenceId = day.Id, PreviousSeat = "Onsite", NewSeat = "Remote", ChangedAt = last.AddDays(-3) },
            new EnrollmentSeatChangeHttpResponse { TrainingOccurrenceId = day.Id, PreviousSeat = "Remote", NewSeat = "Onsite", ChangedAt = last }
        ];
        Listing(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day-changed").Select(changed => changed.TextContent.Trim())
            .Should().Equal($"You changed this seat on {SessionTimes.Day(last)}."));
    }

    /// <summary>
    /// A participant who follows some days in the room and others remotely reads both ways in
    /// (ADR 0138, ADR 0142).
    /// </summary>
    [Fact]
    public void SeatsOfBothKinds_ReadBothWaysIn()
    {
        var enrollment = AHybridEnrollment(
            ADay(DateTimeOffset.UtcNow.AddDays(30), "Onsite"),
            ADay(DateTimeOffset.UtcNow.AddDays(31), "Remote"));
        enrollment.Session!.Access = new SessionAccessHttpResponse
        {
            Street = "Rue Royale 12",
            PostalCode = "1000",
            City = "Brussels",
            RemoteUrl = "https://meet.example.org/ddd"
        };
        Listing(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.Find(".th-enrollment-join").GetAttribute("href").Should().Be("https://meet.example.org/ddd"));
        page.Find(".th-enrollment-place").TextContent.Trim().Should().Be("Rue Royale 12, 1000 Brussels");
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

    /// <summary>A refusal survives a later cancellation or a missing session. No private explanation, seat action or access survives it.</summary>
    [Theory]
    [InlineData(true, "Published")]
    [InlineData(true, "Canceled")]
    [InlineData(false, "Published")]
    public void ARefusalShowsTheAgreedRefundAndTheWayToWriteToTheTrainer(bool sessionRead, string sessionStatus)
    {
        var trainerId = Guid.CreateVersion7();
        var refusedAt = new DateTimeOffset(2027, 3, 1, 23, 30, 0, TimeSpan.Zero);
        var enrollment = AnEnrollment(Guid.CreateVersion7(), "Event storming", sessionStatus,
            status: "Refused", sessionRead: sessionRead,
            access: new SessionAccessHttpResponse { RemoteUrl = "https://meet.example.org/private" });
        enrollment.RefusedAt = refusedAt;
        enrollment.RefusedByTrainerId = trainerId;
        enrollment.FullRefundDue = 544.50;
        enrollment.AdditionalProperties["refusalMotive"] = "DisturbsOthers";
        enrollment.AdditionalProperties["refusalExplanation"] = "Private observation";
        Listing(enrollment);

        var page = Render<Enrollments>();

        page.Find(".th-enrollment-status").TextContent.Trim().Should().Be("Refused");
        page.Find(".th-enrollment-refusal").TextContent.Trim().Should()
            .Be($"The trainer refused your enrollment on {SessionTimes.Day(refusedAt)}.");
        page.Find(".th-enrollment-refund").TextContent.Should().Contain("owed a full refund of 544.50 €");
        page.Find(".th-enrollment-contact").GetAttribute("href").Should().Be($"/catalog/trainers/{trainerId}");
        page.FindAll(".th-enrollment-withdraw, .th-enrollment-day-change, .th-enrollment-access").Should().BeEmpty();
        page.Markup.Should().NotContain("DisturbsOthers").And.NotContain("Private observation").And.NotContain("meet.example.org");
    }

    /// <summary>
    /// A refusal that names no trainer, theirs having no public page, still says what happened and what
    /// is owed, and offers no link that would lead nowhere (ENR-107, ADR 0208).
    /// </summary>
    [Fact]
    public void ARefusalWithoutATrainerToWriteTo_KeepsTheNoticeAndTheRefund_AndOffersNoLink()
    {
        var refusedAt = new DateTimeOffset(2027, 3, 1, 23, 30, 0, TimeSpan.Zero);
        var enrollment = AnEnrollment(Guid.CreateVersion7(), "Event storming", status: "Refused");
        enrollment.RefusedAt = refusedAt;
        enrollment.FullRefundDue = 544.50;
        Listing(enrollment);

        var page = Render<Enrollments>();

        page.Find(".th-enrollment-status").TextContent.Trim().Should().Be("Refused");
        page.Find(".th-enrollment-refusal").TextContent.Trim().Should()
            .Be($"The trainer refused your enrollment on {SessionTimes.Day(refusedAt)}.");
        page.Find(".th-enrollment-refund").TextContent.Should().Contain("owed a full refund of 544.50 €");
        page.FindAll(".th-enrollment-contact").Should().BeEmpty();
        page.Markup.Should().NotContain("/catalog/trainers/").And.NotContain("Write to the trainer");
    }

    /// <summary>The participant's notice and contact link use their language even without a date.</summary>
    [Theory]
    [InlineData("fr", "Refusée", "Le formateur a refusé", "remboursement intégral", "Écrire au formateur")]
    [InlineData("ru", "Отказано", "Преподаватель отказал", "полный возврат", "Написать преподавателю")]
    public void TheRefusalUsesTheMembersLanguage(string culture, string status, string notice, string refund, string contact)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var enrollment = AnEnrollment(Guid.CreateVersion7(), "Event storming", status: "Refused");
            enrollment.RefusedByTrainerId = Guid.CreateVersion7();
            enrollment.FullRefundDue = 544.50;
            Listing(enrollment);

            var page = Render<Enrollments>();

            page.Find(".th-enrollment-status").TextContent.Should().Contain(status);
            page.Find(".th-enrollment-refusal").TextContent.Should().Contain(notice);
            page.Find(".th-enrollment-refund").TextContent.Should().Contain(refund);
            page.Find(".th-enrollment-contact").TextContent.Should().Contain(contact);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>A failed page change clears the earlier actions. Retrying loads the requested page, including its refusals.</summary>
    [Fact]
    public async Task FailedPageChangeOffersRetryInsteadOfStaleEnrollments()
    {
        var active = AnEnrollment(Guid.CreateVersion7(), "Domain modeling");
        var refused = AnEnrollment(Guid.CreateVersion7(), "Event storming", status: "Refused");
        _enrollments.Setup(client => client.GetMineAsync(1, null))
            .ReturnsAsync(new PagedHttpResponseOfEnrollmentHttpResponse { Items = [active], Page = 1, TotalPages = 2 });
        _enrollments.SetupSequence(client => client.GetMineAsync(2, null))
            .ThrowsAsync(ApiExceptions.Unreachable())
            .ReturnsAsync(new PagedHttpResponseOfEnrollmentHttpResponse { Items = [refused], Page = 2, TotalPages = 2 });
        var page = Render<Enrollments>();

        await page.InvokeAsync(() => page.FindComponent<MudPagination>().Instance.SelectedChanged.InvokeAsync(2));

        page.FindAll(".th-enrollments-failed").Should().ContainSingle();
        page.FindAll(".th-enrollments-none, .th-enrollment-withdraw").Should().BeEmpty();
        page.Find(".th-enrollments-retry").Click();
        page.WaitForAssertion(() => page.Find(".th-enrollment-status").TextContent.Trim().Should().Be("Refused"));
        page.FindAll(".th-enrollment-contact").Should().BeEmpty();
    }

    /// <summary>Queued page changes cannot replace a refusal with an older response offering withdrawal.</summary>
    [Fact]
    public async Task ASlowPageCannotReplaceTheLatestRefusal()
    {
        var active = AnEnrollment(Guid.CreateVersion7(), "Domain modeling");
        var refused = AnEnrollment(Guid.CreateVersion7(), "Event storming", status: "Refused");
        var pending = new TaskCompletionSource<PagedHttpResponseOfEnrollmentHttpResponse>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _enrollments.Setup(client => client.GetMineAsync(1, null))
            .ReturnsAsync(new PagedHttpResponseOfEnrollmentHttpResponse { Items = [active], Page = 1, TotalPages = 3 });
        _enrollments.Setup(client => client.GetMineAsync(2, null)).Returns(pending.Task);
        _enrollments.Setup(client => client.GetMineAsync(3, null))
            .ReturnsAsync(new PagedHttpResponseOfEnrollmentHttpResponse { Items = [refused], Page = 3, TotalPages = 3 });
        var page = Render<Enrollments>();
        var select = page.FindComponent<MudPagination>().Instance.SelectedChanged;

        var second = page.InvokeAsync(() => select.InvokeAsync(2));
        page.WaitForAssertion(() => page.FindAll(".th-enrollments-loading").Should().ContainSingle());
        await page.InvokeAsync(() => select.InvokeAsync(3));
        pending.SetResult(new PagedHttpResponseOfEnrollmentHttpResponse { Items = [active], Page = 2, TotalPages = 3 });
        await second;

        page.Find(".th-enrollment-status").TextContent.Trim().Should().Be("Refused");
        page.FindAll(".th-enrollment-withdraw").Should().BeEmpty();
    }

    // What a cell reads once its line breaks and indentation are one space each, as a reader hears
    // it: a title and the word beside it stay two words.
    private static string WordsOf(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A declaration and an optional request concern only the selected future class.</summary>
    [Theory]
    [InlineData("Report only", false)]
    [InlineData("Report and request an excused absence", true)]
    [InlineData("Cancel", null)]
    public async Task ReportingAnAbsence_LeavesTheSeatAlone(string action, bool? request)
    {
        var now = DateTimeOffset.UtcNow;
        var future = ADay(now.AddDays(2), "Remote");
        var interrupted = ADay(now.AddDays(3), "Remote");
        interrupted.InterruptedStart = now.AddHours(-2);
        var enrollment = AnEnrollmentOver(ADay(now, "Onsite"), APostponedDay(now.AddDays(1)), future, interrupted);
        Listing(enrollment);
        _enrollments.Setup(client => client.ReportAbsenceAsync(enrollment.Id, future.Id, It.IsAny<ReportAbsenceHttpRequest>()))
            .Callback(() => future.AbsenceStatus = request == true ? "Pending" : "Reported")
            .Returns(Task.CompletedTask);

        var page = await ChangeAbsenceAsync(action);

        if (request is { } requested)
        {
            page.WaitForAssertion(() => page.Find(".th-absence-status").TextContent.Trim().Should().Be(
                requested ? "Absence reported. Request pending." : "Absence reported without a request."));
            _enrollments.Verify(client => client.ReportAbsenceAsync(enrollment.Id, future.Id,
                It.Is<ReportAbsenceHttpRequest>(body => body.RequestJustification == requested)), Times.Once);
        }
        else
        {
            _enrollments.Verify(client => client.ReportAbsenceAsync(It.IsAny<Guid>(), It.IsAny<Guid>(),
                It.IsAny<ReportAbsenceHttpRequest>()), Times.Never);
        }

        _enrollments.Verify(client => client.WithdrawEnrollmentAsync(It.IsAny<Guid>(), It.IsAny<bool?>()), Times.Never);
    }

    /// <summary>ATT-29. Reporting an absence keeps the right to make the class up, and withdrawing the report gives it up.</summary>
    [Theory]
    [InlineData("en", false, "lets you ask to make it up later")]
    [InlineData("en", true, "Without a report, you cannot ask to make up this class.")]
    [InlineData("fr", false, "vous permet aussi de demander à le rattraper")]
    [InlineData("fr", true, "Sans déclaration, vous ne pourrez pas demander à rattraper ce cours.")]
    [InlineData("ru", false, "вы сможете потом попросить об отработке")]
    [InlineData("ru", true, "Без этого сообщения вы не сможете попросить об отработке занятия.")]
    public async Task TheAbsenceDialogs_SayWhatTheyChangeForAMakeUp(string culture, bool reported, string consequence)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var day = ADay(DateTimeOffset.UtcNow.AddDays(1), "Onsite");
            day.AbsenceStatus = reported ? "Reported" : null;
            Listing(AnEnrollmentOver(day));
            var dialogs = Render<MudDialogProvider>();
            var page = Render<Enrollments>();

            await page.InvokeAsync(() => page.Find(".th-absence-change").Click());

            dialogs.WaitForAssertion(() => dialogs.Find(".mud-dialog").TextContent.Should().Contain(consequence));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>After a deadline refusal the refreshed page no longer offers the stale action.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RetractingAnAbsence_RefreshesTheDayEvenAfterARefusal(bool refused)
    {
        var day = ADay(DateTimeOffset.UtcNow.AddDays(1), "Onsite");
        day.AbsenceStatus = "Accepted";
        var enrollment = AnEnrollmentOver(day);
        Listing(enrollment);
        var attempt = _enrollments.Setup(client => client.RetractAbsenceAsync(enrollment.Id, day.Id));
        if (refused)
        {
            attempt.Callback(() => day.StartsAt = DateTimeOffset.UtcNow.AddMinutes(-1))
                .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(409, "The class has started."));
        }
        else
        {
            attempt.Callback(() => day.AbsenceStatus = null).Returns(Task.CompletedTask);
        }

        var page = await ChangeAbsenceAsync("Withdraw absence report");

        page.WaitForAssertion(() => Shown().Should().Contain(snackbar =>
            snackbar.Message == (refused ? "The class has started." : "Absence report withdrawn.")));
        page.FindAll(".th-absence-change").Should().HaveCount(refused ? 0 : 1);
        page.FindAll(".th-absence-status").Should().HaveCount(refused ? 1 : 0);
        _enrollments.Verify(client => client.RetractAbsenceAsync(enrollment.Id, day.Id), Times.Once);
    }

    /// <summary>Participants can still see the decision after the reporting deadline.</summary>
    [Theory]
    [InlineData("en", "Accepted", "Absence reported. Request accepted.")]
    [InlineData("fr", "Rejected", "Absence signalée. Demande refusée.")]
    [InlineData("ru", "Pending", "Сообщение об отсутствии получено. Запрос на рассмотрении.")]
    public void AfterTheStart_TheParticipantStillSeesTheDecision(string culture, string status, string message)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var day = ADay(DateTimeOffset.UtcNow.AddMinutes(-1), "Onsite");
            day.AbsenceStatus = status;
            Listing(AnEnrollmentOver(day));

            var page = Render<Enrollments>();

            page.Find(".th-absence-status").TextContent.Trim().Should().Be(message);
            page.FindAll(".th-absence-change").Should().BeEmpty();
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>A former or inactive participant cannot report or retract.</summary>
    [Fact]
    public void InactiveEnrollments_HideAbsenceControls()
    {
        Listing(AnEnrollment(Guid.CreateVersion7(), "DDD", status: "Withdrawn"),
            AnEnrollment(Guid.CreateVersion7(), "CQRS", sessionStatus: "Canceled"));

        var page = Render<Enrollments>();

        page.FindAll(".th-enrollment-day").Should().HaveCount(2);
        page.FindAll(".th-absence-change").Should().BeEmpty();
    }

    /// <summary>
    /// AC-ENR-58. Before declining a moved class, the member reads both slots, the deadline, what is
    /// owed and the classes they keep. The answer names the start they were shown.
    /// </summary>
    /// <param name="culture">The language of the screen.</param>
    /// <param name="action">The button.</param>
    /// <param name="free">Whether the seat cost nothing.</param>
    /// <param name="share">What the dialog says of the price.</param>
    [Theory]
    [InlineData("en", "Decline this class", false, "nothing is paid now")]
    [InlineData("en", "Decline this class", true, "free")]
    [InlineData("fr", "Refuser cette séance", false, "rien n’est versé maintenant")]
    [InlineData("ru", "Отказаться от занятия", false, "сейчас ничего не выплачивается")]
    public async Task DecliningAMovedClass_ShowsWhatItChanges_ThenSendsTheStartShown(string culture, string action, bool free, string share)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var moved = AMovedDay();
            var kept = ADay(DateTimeOffset.UtcNow.AddDays(30), "Onsite");
            var enrollment = AnEnrollmentOver(
                ADay(DateTimeOffset.UtcNow.AddDays(-3), "Onsite"), moved, APostponedDay(DateTimeOffset.UtcNow.AddDays(5)), kept);
            enrollment.AgreedPrice.AmountIncludingVat = free ? 0 : 121;
            Listing(enrollment);

            var (page, dialogs) = await OpenDeclineAsync();

            page.Find(".th-enrollment-day-agreed").TextContent.Should().Contain(SessionTimes.Day(moved.AgreedStart!.Value));
            page.Find(".th-enrollment-day-answer-by").TextContent.Should().Contain(SessionTimes.Day(moved.StartsAt));
            dialogs.Find(".th-decline-agreed").TextContent.Should().Contain(SessionTimes.Day(moved.AgreedStart!.Value));
            dialogs.Find(".th-decline-new").TextContent.Should().Contain(SessionTimes.Day(moved.StartsAt));
            dialogs.Find(".th-decline-deadline").TextContent.Should().Contain(SessionTimes.Time(moved.StartsAt));
            dialogs.Find(".th-decline-share").TextContent.Should().ContainEquivalentOf(share);
            dialogs.FindAll(".th-decline-remaining").Should().ContainSingle()
                .Which.TextContent.Should().Contain(SessionTimes.Day(kept.StartsAt));
            dialogs.Find(".th-decline-confirm").TextContent.Trim().Should().Be(action);
            dialogs.Find(".th-decline-confirm").Click();

            page.WaitForAssertion(() => _enrollments.Verify(client => client.DeclineOccurrenceAsync(enrollment.Id, moved.Id,
                It.Is<DeclineOccurrenceHttpRequest>(request => request.ExpectedStart == moved.StartsAt)), Times.Once));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>ENR-64. Keeping the seat answers nothing, and the dialog says when no other class has a date.</summary>
    [Fact]
    public async Task KeepingTheSeatOfAMovedClass_SendsNothing()
    {
        Listing(AnEnrollmentOver(AMovedDay()));

        var (page, dialogs) = await OpenDeclineAsync();
        dialogs.FindAll(".th-decline-none").Should().ContainSingle();
        dialogs.Find(".th-decline-keep").Click();

        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-decline-confirm").Should().BeEmpty());
        page.FindAll(".th-enrollment-day-decline").Should().ContainSingle();
        _enrollments.Verify(client => client.DeclineOccurrenceAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<DeclineOccurrenceHttpRequest>()), Times.Never);
    }

    /// <summary>ENR-64. An answer to an obsolete slot is refused, and the page then shows the latest one.</summary>
    [Fact]
    public async Task DecliningAClassMovedAgain_SaysSo_AndShowsItsLatestSlot()
    {
        var shown = AMovedDay();
        var latest = AMovedDay();
        latest.Id = shown.Id;
        latest.StartsAt = shown.StartsAt.AddDays(9);
        latest.EndsAt = shown.EndsAt.AddDays(9);
        var enrollment = AnEnrollmentOver(shown);
        _enrollments.SetupSequence(client => client.GetMineAsync(1, null))
            .ReturnsAsync(APageOf(enrollment)).ReturnsAsync(APageOf(AnEnrollmentOver(latest)));
        _enrollments.Setup(client => client.DeclineOccurrenceAsync(enrollment.Id, shown.Id, It.IsAny<DeclineOccurrenceHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(409, "This class moved again."));

        var (page, dialogs) = await OpenDeclineAsync();
        dialogs.Find(".th-decline-confirm").Click();

        page.WaitForAssertion(() => Shown().Should().Contain(message => message.Message == "This class moved again."));
        page.WaitForAssertion(() => page.Find(".th-enrollment-day-time").TextContent.Should().Contain(SessionTimes.Day(latest.StartsAt)));
    }

    /// <summary>
    /// ENR-65. A declined class is read apart, with the share owed while the session goes on. It
    /// offers nothing and says nothing of the seat held for the other classes.
    /// </summary>
    /// <param name="sessionStatus">Where the session stands.</param>
    /// <param name="price">The price agreed to.</param>
    /// <param name="owed">Whether the page announces the share.</param>
    [Theory]
    [InlineData("Published", 121, true)]
    [InlineData("Published", 0, false)]
    [InlineData("Canceled", 121, false)]
    public void ADeclinedClass_IsListedApart(string sessionStatus, double price, bool owed)
    {
        var declined = AMovedDay();
        declined.Seat = "Remote";
        declined.CanDecline = false;
        declined.DeclinedAt = DateTimeOffset.UtcNow.AddDays(-1);
        var enrollment = AHybridEnrollment(declined, ADay(DateTimeOffset.UtcNow.AddDays(20), "Onsite"));
        enrollment.Session!.Status = sessionStatus;
        enrollment.AgreedPrice.AmountIncludingVat = price;
        Listing(enrollment);

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day-declined").Should().ContainSingle()
            .Which.TextContent.Should().Contain($"You declined this class on {SessionTimes.Day(declined.DeclinedAt.Value)}."));
        page.FindAll(".th-enrollment-day").Should().ContainSingle();
        page.FindAll(".th-enrollment-day-share").Should().HaveCount(owed ? 1 : 0);
        page.FindAll(".th-enrollment-day-decline").Should().BeEmpty();
        page.Find(".th-enrollment-seat").TextContent.Trim().Should().Be("On site");
    }

    /// <summary>ENR-64. A page left open past the new start offers no answer that could only be refused.</summary>
    [Fact]
    public void AMovedClassAlreadyStarted_OffersNoAnswer()
    {
        var started = AMovedDay();
        started.StartsAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        Listing(AnEnrollmentOver(started));

        var page = Render<Enrollments>();

        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day-agreed").Should().ContainSingle());
        page.FindAll(".th-enrollment-day-decline, .th-enrollment-day-answer-by").Should().BeEmpty();
    }

    private async Task<(IRenderedComponent<Enrollments> Page, IRenderedComponent<MudDialogProvider> Dialogs)> OpenDeclineAsync()
    {
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day-decline").Should().ContainSingle());

        await page.InvokeAsync(() => page.Find(".th-enrollment-day-decline").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-decline-confirm").Should().ContainSingle());
        return (page, dialogs);
    }

    // A class moved a week later since the member enrolled, which they may still decline.
    private static EnrollmentOccurrenceHttpResponse AMovedDay()
    {
        var day = ADay(DateTimeOffset.UtcNow.AddDays(12), "Onsite");
        day.AgreedStart = day.StartsAt.AddDays(-7);
        day.AgreedEnd = day.EndsAt.AddDays(-7);
        day.CanDecline = true;
        return day;
    }

    private async Task<IRenderedComponent<Enrollments>> ChangeAbsenceAsync(string action)
    {
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.FindAll(".th-absence-change").Should().ContainSingle());

        await page.InvokeAsync(() => page.Find(".th-absence-change").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Brussels time"));
        dialogs.FindAll("button").Single(button => button.TextContent.Trim() == action).Click();
        return page;
    }

    private void Listing(params EnrollmentHttpResponse[] enrollments) =>
        _enrollments
            .Setup(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(APageOf(enrollments));

    private static PagedHttpResponseOfEnrollmentHttpResponse APageOf(params EnrollmentHttpResponse[] enrollments) => new()
    {
        Items = [.. enrollments],
        Page = 1,
        TotalCount = enrollments.Length,
        TotalPages = 1
    };

    private Moq.Language.Flow.ISetup<IEnrollmentClient, Task> Changing() =>
        _enrollments.Setup(client => client.ChangeEnrollmentSeatAsync(
            It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<ChangeEnrollmentSeatHttpRequest>()));

    // Asks for the one change the page offers and confirms it under the name the dialog gives it.
    private async Task<IRenderedComponent<Enrollments>> ChangeTheOnlyDayAsync(string action)
    {
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.FindAll(".th-enrollment-day-change").Should().ContainSingle());

        await page.InvokeAsync(() => page.Find(".th-enrollment-day-change").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll("button").Should().Contain(button => button.TextContent.Trim() == action));
        dialogs.FindAll("button").Last(button => button.TextContent.Trim() == action).Click();

        return page;
    }

    private async Task<(IRenderedComponent<Enrollments> Page, IRenderedComponent<MudDialogProvider> Dialogs)> OpenDepartureAsync()
    {
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.FindAll(".th-enrollment-leave").Should().ContainSingle());
        page.FindAll(".th-enrollment-withdraw").Should().BeEmpty();

        await page.InvokeAsync(() => page.Find(".th-enrollment-leave").Click());
        dialogs.WaitForAssertion(() => dialogs.FindAll(".th-leave-confirm").Should().ContainSingle());
        _enrollments.Verify(client => client.LeaveEnrollmentAsync(It.IsAny<Guid>()), Times.Never);
        return (page, dialogs);
    }

    // Asks for the one withdrawal the page offers and confirms it.
    private async Task<IRenderedComponent<Enrollments>> WithdrawFromTheOnlySessionAsync()
    {
        var dialogs = Render<MudDialogProvider>();
        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.FindAll(".th-enrollment-withdraw").Should().ContainSingle());

        await page.InvokeAsync(() => page.Find(".th-enrollment-withdraw").Click());
        dialogs.WaitForAssertion(() => dialogs.Markup.Should().Contain("Withdraw from this session?"));
        dialogs.FindAll("button").Last(button => button.TextContent.Trim() == "Withdraw").Click();

        return page;
    }

    // A confirmed enrollment in a session that offers both seats, delivered on the days given.
    private static EnrollmentHttpResponse AHybridEnrollment(params EnrollmentOccurrenceHttpResponse[] days)
    {
        var enrollment = AnEnrollment(Guid.CreateVersion7(), "Event storming");
        enrollment.Session!.Mode = "Hybrid";
        enrollment.Session.Occurrences = [.. days];

        return enrollment;
    }

    // A confirmed enrollment in a session delivered on the days given, on site.
    private static EnrollmentHttpResponse AnEnrollmentOver(params EnrollmentOccurrenceHttpResponse[] days)
    {
        var enrollment = AnEnrollment(Guid.CreateVersion7(), "Event storming");
        enrollment.Session!.Occurrences = [.. days];

        return enrollment;
    }

    // A confirmed enrollment whose seat is held with nothing scheduled ahead, as the API reads it:
    // not active, awaiting new dates, and given no way in (ENR-52).
    private static EnrollmentHttpResponse AnEnrollmentAwaitingNewDates(params EnrollmentOccurrenceHttpResponse[] days)
    {
        var enrollment = AnEnrollmentOver(days);
        enrollment.IsActive = false;
        enrollment.AwaitsNewDates = true;

        return enrollment;
    }

    // The sentence a former slot is written with, from the words of one language.
    private static string FormerSlot(string words, EnrollmentOccurrenceHttpResponse day) => string.Format(
        CultureInfo.InvariantCulture, words, SessionTimes.Day(day.StartsAt), SessionTimes.Time(day.StartsAt), SessionTimes.Time(day.EndsAt));

    // A day called off without a new date: the API keeps publishing its former slot, flagged.
    private static EnrollmentOccurrenceHttpResponse APostponedDay(DateTimeOffset formerStart)
    {
        var day = ADay(formerStart, "Onsite");
        day.Postponed = true;

        return day;
    }

    // A day with the seat held for it; the seat may change until 48 hours before it starts, which
    // is the API's to say and only an instant here.
    private static EnrollmentOccurrenceHttpResponse ADay(DateTimeOffset startsAt, string seat) => new()
    {
        Id = Guid.CreateVersion7(),
        StartsAt = startsAt,
        EndsAt = startsAt.AddHours(3),
        Seat = seat,
        SeatChangesUntil = startsAt.AddHours(-48)
    };

    // An enrollment taken under one title, in a training the catalog calls another now, or none
    // once the training is deleted; `agreedTitle` is none for an enrollment that kept no title.
    // A training the administration withholds is off the offer, and the API says both.
    private static EnrollmentHttpResponse AnEnrollmentTakenAs(
        string? agreedTitle, string? nowCalled, bool onOffer = true, bool sessionRead = true, bool withheld = false)
    {
        var enrollment = AnEnrollment(Guid.CreateVersion7(), nowCalled ?? "Deleted since", sessionRead: sessionRead);
        enrollment.AgreedTitle = agreedTitle;
        if (enrollment.Session is { } session)
        {
            session.TrainingTitle = nowCalled;
            session.TrainingIsOnOffer = onOffer;
            session.TrainingIsWithheld = withheld;
        }

        return enrollment;
    }

    // An enrollment taken under the title the catalog still states, in a training on offer.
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
            AgreedTitle = title,
            AgreedPrice = new TrainingSessionPriceHttpResponse
            {
                AmountExcludingVat = 450,
                VatRate = 21,
                Vat = 94.5,
                AmountIncludingVat = 544.5
            },
            EnrolledAt = DateTimeOffset.UtcNow.AddDays(-2),
            Status = status,
            IsActive = sessionRead && status == "Confirmed" && sessionStatus == "Published",
            Session = sessionRead ? new EnrollmentSessionHttpResponse
            {
                Id = Guid.CreateVersion7(),
                TrainingId = trainingId,
                TrainingTitle = title,
                TrainingIsOnOffer = true,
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

    /// <summary>
    /// The way to the survey is offered with its deadline until the participant answers, and leads to their answer afterward,
    /// also once the survey is closed (ADR 0220).
    /// </summary>
    [Theory]
    [InlineData(false, 13, "Give your opinion", true)]
    [InlineData(true, 13, "Your opinion", false)]
    [InlineData(true, -30, "Your opinion", false)]
    public void ASurvey_LeadsToTheFormAndThenToTheAnswer(bool answered, int days, string link, bool deadline)
    {
        var closesAt = DateTimeOffset.UtcNow.AddDays(days);
        var completed = AnEnrollment(Guid.NewGuid(), "Event storming", sessionStatus: "Completed");
        completed.Feedback = new FeedbackInvitationHttpResponse { Answered = answered, ClosesAt = closesAt };
        Listing(completed);

        var page = Render<Enrollments>();

        var way = page.Find(".th-enrollment-feedback");
        way.TextContent.Trim().Should().Be(link);
        way.GetAttribute("href").Should().Be($"/account/enrollments/{completed.Id}/feedback");
        page.Find(".th-enrollment-actions").TextContent.Contains(SessionTimes.Day(closesAt), StringComparison.Ordinal).Should().Be(deadline);
    }

    /// <summary>
    /// A suspended member is offered no survey. One that outlasts the suspension says between which instants they can
    /// answer it, and one that closes first says that it does.
    /// </summary>
    [Theory]
    [InlineData("2027-06-03T10:00:00Z", 0, "from Sunday, 30 May 2027 at 12:00, and before Thursday, 03 June 2027 at 12:00, Brussels time")]
    [InlineData("2027-06-03T10:00:00Z", 37, "from Sunday, 30 May 2027 at 12:01, and before Thursday, 03 June 2027 at 12:00, Brussels time")]
    [InlineData("2027-05-30T10:00:00Z", 0, "this survey closes before you can give them again")]
    [InlineData("2027-04-16T10:00:00Z", 0, "this survey closes before you can give them again")]
    public void ASuspendedMember_IsOfferedNoSurvey_AndReadsWhichOnesTheyCanStillAnswer(string closesAt, int seconds, string sentence)
    {
        var completed = AnEnrollment(Guid.NewGuid(), "Event storming", sessionStatus: "Completed");
        completed.Feedback = new FeedbackInvitationHttpResponse
        {
            ClosesAt = FeedbackRightSamples.Utc(closesAt),
            SuspendedUntil = FeedbackRightSamples.SuspensionEnd.AddSeconds(seconds)
        };
        Listing(completed);

        var page = Render<Enrollments>();

        page.FindAll(".th-enrollment-feedback").Should().BeEmpty();
        page.Find(".th-enrollment-feedback-suspended").TextContent.Should().Contain(sentence);
    }

    /// <summary>An answer already given stays within reach during a suspension: it can still be read and deleted.</summary>
    [Fact]
    public void ASuspendedMember_StillReachesTheAnswerTheyGave()
    {
        var completed = AnEnrollment(Guid.NewGuid(), "Event storming", sessionStatus: "Completed");
        completed.Feedback = new FeedbackInvitationHttpResponse
        {
            Answered = true,
            ClosesAt = FeedbackRightSamples.Utc("2027-04-16T10:00:00Z"),
            SuspendedUntil = FeedbackRightSamples.SuspensionEnd
        };
        Listing(completed);

        var page = Render<Enrollments>();

        page.Find(".th-enrollment-feedback").TextContent.Trim().Should().Be("Your opinion");
        page.FindAll(".th-enrollment-feedback-suspended").Should().BeEmpty();
    }

    /// <summary>Whoever is not invited and never answered reads nothing about a survey.</summary>
    [Fact]
    public void WithoutASurvey_NoLinkIsShown()
    {
        Listing(AnEnrollment(Guid.NewGuid(), "Event storming", sessionStatus: "Completed"));

        Render<Enrollments>().FindAll(".th-enrollment-feedback").Should().BeEmpty();
    }

    /// <summary>Both a reply and a stale page refresh the holder's own schedule. Neither withdraws.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reconfirmation_ReloadsAfterSuccessOrRefusal(bool accepted)
    {
        var revision = Guid.NewGuid();
        var open = AnEnrollment(Guid.NewGuid(), "Advanced C#");
        open.ReconfirmationScheduleId = revision;
        var current = AnEnrollment(Guid.NewGuid(), "Advanced C#");
        current.Id = open.Id;
        current.Reconfirmed = accepted;
        _enrollments.SetupSequence(client => client.GetMineAsync(It.IsAny<int?>(), It.IsAny<int?>()))
            .ReturnsAsync(APageOf(open)).ReturnsAsync(APageOf(current));
        var request = _enrollments.Setup(client => client.ReconfirmEnrollmentAsync(open.Id, revision));
        if (accepted)
        {
            request.Returns(Task.CompletedTask);
        }
        else
        {
            request.ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(409, "Review your enrollment."));
        }

        var page = Render<Enrollments>();
        page.WaitForAssertion(() => page.FindAll(".th-reconfirm").Should().ContainSingle());
        await page.Find(".th-reconfirm").ClickAsync(new());
        page.WaitForAssertion(() => page.FindAll(".th-reconfirm").Should().BeEmpty());
        page.FindAll(".th-reconfirmed").Should().HaveCount(accepted ? 1 : 0);
        Shown().Should().Contain(message => message.Message == (accepted ? "Attendance reconfirmed." : "Review your enrollment."));
        page.FindAll(".th-enrollment-withdraw").Should().ContainSingle();
        _enrollments.Verify(client => client.WithdrawEnrollmentAsync(It.IsAny<Guid>(), It.IsAny<bool?>()), Times.Never);
    }
}
