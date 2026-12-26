using System.Globalization;
using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using MudBlazor;
using TrainingHub.Blazor.Client.Components.Sessions;
using TrainingHub.Blazor.Client.Tests.Infrastructure;
using TrainingHub.GeneratedClients;
using Xunit;

namespace TrainingHub.Blazor.Client.Tests.Components.Sessions;

/// <summary>
/// What a session says about itself, each part saved on the version the page read (ADR 0010).
/// </summary>
public sealed class SessionDescriptionTests : ComponentTest
{
    // What the period, the minimum and the price would let the trainer type into.
    private const string OtherOpenFields =
        ".th-description-period input:not([disabled]), .th-description-minimum input:not([disabled]), .th-description-price input:not([disabled])";

    private static readonly string[] DeliveryFields =
    [
        "mode", "venue-name", "room-code", "street", "postal-code", "city", "access-instructions",
        "onsite-capacity", "remote-url", "remote-instructions"
    ];

    private readonly Mock<ITrainingSessionClient> _sessions = new();

    /// <summary>Registers the session client.</summary>
    public SessionDescriptionTests() => Services.AddSingleton(_sessions.Object);

    /// <summary>
    /// A hybrid session shows the place and the remote room, filled from what it says.
    /// </summary>
    [Fact]
    public void AHybridSession_ShowsThePlaceAndTheRemoteRoom()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());

        var description = RenderDescription(session, editable: true);

        description.Find(".th-delivery-street input").GetAttribute("value").Should().Be("Rue de la Loi 16");
        description.Find(".th-delivery-remote-url input").GetAttribute("value").Should().Be("https://meet.example.com/session");
        description.Find(".th-price-current").TextContent.Trim().Should().Be("A participant pays 544.50 € incl. VAT.");
    }

    /// <summary>Saving the minimum sends it on the version read, and asks the page to read again.</summary>
    [Fact]
    public void SavingTheMinimum_SendsItOnTheVersionRead()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        var changed = 0;

        var description = Render<SessionDescription>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Version, "\"v7\"")
            .Add(view => view.Editable, true)
            .Add(view => view.Changed, () => changed++));
        description.Find(".th-minimum-save").Click();

        description.WaitForAssertion(() => _sessions.Verify(client => client.ChangeTrainingSessionMinimumParticipantsAsync(
            session.Id, "\"v7\"", It.Is<ChangeTrainingSessionMinimumParticipantsHttpRequest>(request => request.MinimumParticipants == 4))));
        changed.Should().Be(1);
        Shown().Should().Contain(snackbar => snackbar.Message == "Minimum saved.");
    }

    /// <summary>
    /// Saving the delivery sends the mode with the place and the remote room it needs, on the
    /// version read.
    /// </summary>
    [Fact]
    public void SavingTheDelivery_SendsTheModeWithWhatItNeeds()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        var description = RenderDescription(session, editable: true);

        description.Find(".th-delivery-save").Click();

        description.WaitForAssertion(() => _sessions.Verify(client => client.ChangeTrainingSessionDeliveryAsync(
            session.Id,
            "\"v1\"",
            It.Is<ChangeTrainingSessionDeliveryHttpRequest>(request =>
                request.Mode == "Hybrid"
                && request.Place!.Street == "Rue de la Loi 16"
                && request.Place.VenueName == null
                && request.Place.RoomCode == null
                && request.OnsiteCapacity == 12
                && request.RemoteRoom!.Url == "https://meet.example.com/session"))));
    }

    /// <summary>A trainer can change or clear a room booking without changing the address.</summary>
    [Theory]
    [InlineData("Onsite", "BXL-B", "BXL-B")]
    [InlineData("Hybrid", "BXL-B", "BXL-B")]
    [InlineData("Hybrid", "   ", null)]
    public void SavingTheRoomCode_KeepsTheAddress(string mode, string entered, string? expected)
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        session.Delivery!.Mode = mode;
        session.Delivery.Place!.RoomCode = "BXL-A";
        var description = RenderDescription(session, editable: true);
        var code = description.Find(".th-delivery-room-code input");
        code.GetAttribute("value").Should().Be("BXL-A");

        code.Change(entered);
        description.Find(".th-delivery-save").Click();

        description.WaitForAssertion(() => _sessions.Verify(client => client.ChangeTrainingSessionDeliveryAsync(
            session.Id, "\"v1\"", It.Is<ChangeTrainingSessionDeliveryHttpRequest>(request =>
                request.Mode == mode && request.Place!.RoomCode == expected
                && request.Place.Street == "Rue de la Loi 16"
                && (mode == "Hybrid" ? request.RemoteRoom != null : request.RemoteRoom == null))), Times.Once()));
    }

    /// <summary>The trainer can correct a refused code without losing the saved location.</summary>
    [Theory]
    [InlineData("BXL-B", ApiExceptions.RoomUnavailable)]
    [InlineData("BXL B", "Use 1 to 40 letters (A–Z), digits or hyphens for the room code.")]
    public void ARefusedRoomChange_LeavesTheCodeAvailableForCorrection(string entered, string reason)
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        session.Delivery!.Place!.RoomCode = "BXL-A";
        _sessions.Setup(client => client.ChangeTrainingSessionDeliveryAsync(
                session.Id, "\"v1\"", It.IsAny<ChangeTrainingSessionDeliveryHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, reason));
        var description = RenderDescription(session, editable: true);

        description.Find(".th-delivery-room-code input").Change(entered);
        description.Find(".th-delivery-save").Click();

        description.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(reason));
        description.Find(".th-delivery-room-code input").GetAttribute("value").Should().Be(entered);
        session.Delivery.Place.RoomCode.Should().Be("BXL-A");
    }

    /// <summary>The optional room field explains when a room is reserved in every language.</summary>
    [Theory]
    [InlineData("en", "Room code (optional)", "Only published sessions")]
    [InlineData("fr", "Code de la salle (facultatif)", "Seules les sessions publiées")]
    [InlineData("ru", "Код аудитории (необязательно)", "только для опубликованных сессий")]
    public void TheRoomCode_ExplainsWhenBookingStarts(string culture, string label, string guidance)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
            var description = RenderDescription(session, editable: true);

            description.Find(".th-delivery-room-code").TextContent.Should().Contain(label).And.Contain(guidance);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    /// <summary>
    /// A draft that says nothing yet asks for a mode first, and a session delivered remotely asks
    /// for no place.
    /// </summary>
    [Fact]
    public void TheMode_DecidesWhichPartsAreAskedFor()
    {
        var draft = TrainingSessionSamples.Draft(Guid.CreateVersion7());
        var remote = TrainingSessionSamples.Published(Guid.CreateVersion7());
        remote.Delivery!.Mode = "Remote";
        remote.Delivery.Place!.RoomCode = "BXL-A";

        var empty = RenderDescription(draft, editable: true);
        var remoteOnly = RenderDescription(remote, editable: true);

        empty.FindAll(".th-delivery-street, .th-delivery-remote-url").Should().BeEmpty();
        empty.Find(".th-delivery-save").HasAttribute("disabled").Should().BeTrue();
        empty.Find(".th-period-save").HasAttribute("disabled").Should().BeTrue();
        remoteOnly.FindAll(".th-delivery-street, .th-delivery-room-code").Should().BeEmpty();
        remoteOnly.FindAll(".th-delivery-remote-url").Should().ContainSingle();

        remoteOnly.Find(".th-delivery-save").Click();

        _sessions.Verify(client => client.ChangeTrainingSessionDeliveryAsync(
            remote.Id, "\"v1\"", It.Is<ChangeTrainingSessionDeliveryHttpRequest>(request => request.Place == null)));
    }

    /// <summary>
    /// Saving the enrollment period sends its days and times as Brussels reads them, which is how
    /// the API reads them back.
    /// </summary>
    [Fact]
    public void SavingTheEnrollmentPeriod_SendsItInBrusselsTime()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        var description = RenderDescription(session, editable: true);

        description.Find(".th-period-save").Click();

        description.WaitForAssertion(() => _sessions.Verify(client => client.ChangeTrainingSessionEnrollmentPeriodAsync(
            session.Id,
            "\"v1\"",
            It.Is<ChangeTrainingSessionEnrollmentPeriodHttpRequest>(request =>
                request.OpensOn == new DateTimeOffset(2027, 2, 13, 0, 0, 0, TimeSpan.Zero)
                && request.OpensAt == new TimeSpan(9, 0, 0)
                && request.ClosesOn == new DateTimeOffset(2027, 3, 10, 0, 0, 0, TimeSpan.Zero)
                && request.ClosesAt == new TimeSpan(9, 0, 0)))));
    }

    /// <summary>Saving the price sends the amount and the rate, and a refusal is told by name.</summary>
    [Fact]
    public void SavingThePrice_SendsTheAmountAndTheRate()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        _sessions
            .Setup(client => client.ChangeTrainingSessionPriceAsync(session.Id, It.IsAny<string?>(), It.IsAny<ChangeTrainingSessionPriceHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, "Somebody has enrolled: the price can no longer change."));
        var description = RenderDescription(session, editable: true);

        description.Find(".th-price-save").Click();

        description.WaitForAssertion(() => Shown().Should().ContainSingle()
            .Which.Message.Should().Be("Somebody has enrolled: the price can no longer change."));
        _sessions.Verify(client => client.ChangeTrainingSessionPriceAsync(
            session.Id,
            "\"v1\"",
            It.Is<ChangeTrainingSessionPriceHttpRequest>(request => request.AmountExcludingVat == 450 && request.VatRate == 21)));
    }

    /// <summary>
    /// FIN-02. Another rate or another amount shows at once what a participant would pay, before
    /// anything is saved, and the values last saved bring the present price back.
    /// </summary>
    [Theory]
    [InlineData("450", 0, "450.00")]
    [InlineData("450", 6, "477.00")]
    [InlineData("450", 12, "504.00")]
    [InlineData("10.10", 6, "10.71")]
    [InlineData("10.50", 21, "12.71")]
    [InlineData("33.33", 6, "35.33")]
    [InlineData("100000", 21, "121,000.00")]
    public async Task ChangingThePrice_ShowsWhatAParticipantWouldPay_BeforeItIsSaved(string amount, int vatRate, string expected)
    {
        var description = RenderDescription(TrainingSessionSamples.Published(Guid.CreateVersion7()), editable: true);

        await EnterPriceAsync(description, amount, vatRate);

        PriceShown(description).Should().Be($"Once the price is saved, a participant will pay {expected} € incl. VAT.");
        _sessions.VerifyNoOtherCalls();

        await EnterPriceAsync(description, "450", 21);

        PriceShown(description).Should().Be("A participant pays 544.50 € incl. VAT.");
    }

    /// <summary>A price the session would refuse announces nothing: the one last saved stays.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("10.005")]
    [InlineData("100000.01")]
    [InlineData("1E+300")]
    public async Task AnAmountTheSessionWouldRefuse_LeavesThePresentPrice(string amount)
    {
        var description = RenderDescription(TrainingSessionSamples.Published(Guid.CreateVersion7()), editable: true);

        await EnterPriceAsync(description, amount, 6);

        PriceShown(description).Should().Be("A participant pays 544.50 € incl. VAT.");
    }

    /// <summary>A draft without a price shows what a participant would pay once it has an amount and a rate.</summary>
    [Fact]
    public async Task ADraftWithoutAPrice_ShowsTheAmountOnceBothPartsAreEntered()
    {
        var description = RenderDescription(TrainingSessionSamples.Draft(Guid.CreateVersion7()), editable: true);

        await EnterPriceAsync(description, "100", null);
        description.FindAll(".th-price-current").Should().BeEmpty();

        await EnterPriceAsync(description, "100", 12);
        PriceShown(description).Should().Be("Once the price is saved, a participant will pay 112.00 € incl. VAT.");
    }

    /// <summary>Once saved and read again, the price the API computed is the present one.</summary>
    [Fact]
    public async Task ASavedPrice_IsReadBackAsThePresentOne()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        var description = RenderDescription(session, editable: true);

        await EnterPriceAsync(description, "450", 6);
        description.Find(".th-price-save").Click();

        description.WaitForAssertion(() => _sessions.Verify(client => client.ChangeTrainingSessionPriceAsync(
            session.Id, "\"v1\"", It.Is<ChangeTrainingSessionPriceHttpRequest>(request =>
                request.AmountExcludingVat == 450 && request.VatRate == 6)), Times.Once()));

        session.Price = new TrainingSessionPriceHttpResponse { AmountExcludingVat = 450, VatRate = 6, Vat = 27, AmountIncludingVat = 477 };
        description.Render(parameters => parameters.Add(view => view.Version, "\"v2\""));

        PriceShown(description).Should().Be("A participant pays 477.00 € incl. VAT.");
    }

    /// <summary>A session read only offers nothing to save.</summary>
    [Fact]
    public void AReadOnlySession_OffersNothingToSave()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1);
        session.Delivery!.Place!.RoomCode = "BXL-A";
        var description = RenderDescription(session, editable: false);

        var code = description.Find(".th-delivery-room-code input");
        code.GetAttribute("value").Should().Be("BXL-A");
        code.HasAttribute("disabled").Should().BeTrue();

        OpenDeliveryFields(description).Should().BeEmpty();
        description.FindAll(OtherOpenFields).Should().BeEmpty();
        description.FindAll(".th-delivery-save, .th-period-save, .th-minimum-save, .th-price-save").Should().BeEmpty();
    }

    /// <summary>
    /// SES-19, SES-20. After the first enrollment only the seats of the room and the remote room
    /// change, and only the delivery can be saved.
    /// </summary>
    [Theory]
    [InlineData("Onsite", new[] { "onsite-capacity" })]
    [InlineData("Remote", new[] { "remote-url", "remote-instructions" })]
    [InlineData("Hybrid", new[] { "onsite-capacity", "remote-url", "remote-instructions" })]
    public void AfterTheFirstEnrollment_OnlyTheRoomStillChanges(string mode, string[] open)
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1);
        session.Delivery!.Mode = mode;

        var description = RenderDescription(session, editable: false, roomEditable: true);

        OpenDeliveryFields(description).Should().BeEquivalentTo(open);
        description.FindAll(OtherOpenFields).Should().BeEmpty();
        description.FindAll(".th-delivery-save").Should().ContainSingle();
        description.FindAll(".th-period-save, .th-minimum-save, .th-price-save").Should().BeEmpty();
    }

    /// <summary>
    /// SES-17. A guest or an occurrence moved elsewhere freezes the mode and the place: the room, the
    /// period, the minimum and the price stay open.
    /// </summary>
    [Theory]
    [InlineData("Onsite", new[] { "onsite-capacity" })]
    [InlineData("Remote", new[] { "remote-url", "remote-instructions" })]
    [InlineData("Hybrid", new[] { "onsite-capacity", "remote-url", "remote-instructions" })]
    public void AFrozenPlace_KeepsTheModeAndThePlaceAlone(string mode, string[] open)
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        session.Delivery!.Mode = mode;

        var description = RenderDescription(session, editable: true, placeFrozen: true);

        OpenDeliveryFields(description).Should().BeEquivalentTo(open);
        description.FindAll(OtherOpenFields).Should().HaveSameCount(RenderDescription(session, editable: true).FindAll(OtherOpenFields))
            .And.NotBeEmpty();
        description.FindAll(".th-delivery-save, .th-period-save, .th-minimum-save, .th-price-save").Should().HaveCount(4);
    }

    /// <summary>The frozen mode and place go back as they were read, on the version read.</summary>
    [Fact]
    public void SavingTheRoom_AfterTheFirstEnrollment_SendsTheModeAndThePlaceUnchanged() =>
        SavesTheRoomAlone(seatsTaken: 1, editable: false, placeFrozen: false);

    /// <summary>They go back unchanged too when a guest or a moved occurrence froze them.</summary>
    [Fact]
    public void SavingTheRoom_WithAFrozenPlace_SendsTheModeAndThePlaceUnchanged() =>
        SavesTheRoomAlone(seatsTaken: 0, editable: true, placeFrozen: true);

    private void SavesTheRoomAlone(int seatsTaken, bool editable, bool placeFrozen)
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken);
        var place = session.Delivery!.Place!;
        place.VenueName = "Salle Horta";
        place.RoomCode = "BXL-A";
        place.AccessInstructions = "Second floor.";
        var description = RenderDescription(session, editable, roomEditable: !editable, placeFrozen);

        description.Find(".th-delivery-onsite-capacity input").Change("20");
        description.Find(".th-delivery-remote-url input").Change("https://meet.example.com/room-2");
        description.Find(".th-delivery-remote-instructions textarea").Change("Join five minutes early.");
        description.Find(".th-delivery-save").Click();

        description.WaitForAssertion(() => _sessions.Verify(client => client.ChangeTrainingSessionDeliveryAsync(
            session.Id, "\"v1\"", It.Is<ChangeTrainingSessionDeliveryHttpRequest>(request =>
                request.Mode == "Hybrid"
                && request.Place!.VenueName == "Salle Horta"
                && request.Place.RoomCode == "BXL-A"
                && request.Place.Street == "Rue de la Loi 16"
                && request.Place.PostalCode == "1000"
                && request.Place.City == "Brussels"
                && request.Place.AccessInstructions == "Second floor."
                && request.OnsiteCapacity == 20
                && request.RemoteRoom!.Url == "https://meet.example.com/room-2"
                && request.RemoteRoom.Instructions == "Join five minutes early.")), Times.Once()));
        Shown().Should().ContainSingle().Which.Message.Should().Be("Delivery saved.");
    }

    /// <summary>A capacity below the seats taken is refused by name and stays there to be corrected.</summary>
    [Fact]
    public void ARefusedCapacity_StaysAvailableForCorrection()
    {
        const string reason = "The room's capacity cannot fall below the seats already taken in it.";
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 3);
        _sessions.Setup(client => client.ChangeTrainingSessionDeliveryAsync(
                session.Id, "\"v1\"", It.IsAny<ChangeTrainingSessionDeliveryHttpRequest>()))
            .ThrowsAsync(ApiExceptions.RefusedWithDomainErrors(400, reason));
        var description = RenderDescription(session, editable: false, roomEditable: true);

        description.Find(".th-delivery-onsite-capacity input").Change("2");
        description.Find(".th-delivery-save").Click();

        description.WaitForAssertion(() => Shown().Should().ContainSingle().Which.Message.Should().Be(reason));
        description.Find(".th-delivery-onsite-capacity input").GetAttribute("value").Should().Be("2");
    }

    /// <summary>A remote room without an address cannot be saved.</summary>
    [Fact]
    public void AnEmptyRemoteAddress_CannotBeSaved()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1);
        var description = RenderDescription(session, editable: false, roomEditable: true);

        description.Find(".th-delivery-remote-url input").Change(" ");

        description.Find(".th-delivery-save").HasAttribute("disabled").Should().BeTrue();
    }

    /// <summary>A late verdict freezes the period even if nobody took a seat.</summary>
    [Fact]
    public void ASettledSessionWithoutEnrollments_OffersNoNewPeriod()
    {
        var session = TrainingSessionSamples.Published(Guid.CreateVersion7());
        session.EnrollmentSettled = true;

        var description = RenderDescription(session, editable: true);

        description.FindAll(".th-period-save").Should().BeEmpty();
    }

    private static string PriceShown(IRenderedComponent<SessionDescription> description) =>
        description.Find(".th-price-current").TextContent.Trim();

    private static async Task EnterPriceAsync(IRenderedComponent<SessionDescription> description, string amount, int? vatRate)
    {
        await description.Find(".th-price-amount input").ChangeAsync(amount);
        await description.InvokeAsync(() => description.FindComponent<MudSelect<int?>>().Instance.ValueChanged.InvokeAsync(vatRate));
    }

    private static IEnumerable<string> OpenDeliveryFields(IRenderedComponent<SessionDescription> description) =>
        DeliveryFields.Where(field => description
            .FindAll($".th-delivery-{field} input:not([disabled]), .th-delivery-{field} textarea:not([disabled])").Count > 0);

    private IRenderedComponent<SessionDescription> RenderDescription(TrainingSessionHttpResponse session, bool editable, bool roomEditable = false, bool placeFrozen = false) =>
        Render<SessionDescription>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Version, "\"v1\"")
            .Add(view => view.Editable, editable)
            .Add(view => view.RoomEditable, roomEditable)
            .Add(view => view.PlaceFrozen, placeFrozen));
}
