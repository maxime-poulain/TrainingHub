using AwesomeAssertions;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Moq;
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
                && request.OnsiteCapacity == 12
                && request.RemoteRoom!.Url == "https://meet.example.com/session"))));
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

        var empty = RenderDescription(draft, editable: true);
        var remoteOnly = RenderDescription(remote, editable: true);

        empty.FindAll(".th-delivery-street, .th-delivery-remote-url").Should().BeEmpty();
        empty.Find(".th-delivery-save").HasAttribute("disabled").Should().BeTrue();
        empty.Find(".th-period-save").HasAttribute("disabled").Should().BeTrue();
        remoteOnly.FindAll(".th-delivery-street").Should().BeEmpty();
        remoteOnly.FindAll(".th-delivery-remote-url").Should().ContainSingle();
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

    /// <summary>A session read only offers nothing to save.</summary>
    [Fact]
    public void AFrozenSession_OffersNothingToSave()
    {
        var description = RenderDescription(TrainingSessionSamples.Published(Guid.CreateVersion7(), seatsTaken: 1), editable: false);

        description.FindAll(".th-delivery-save, .th-period-save, .th-minimum-save, .th-price-save").Should().BeEmpty();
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

    private IRenderedComponent<SessionDescription> RenderDescription(TrainingSessionHttpResponse session, bool editable) =>
        Render<SessionDescription>(parameters => parameters
            .Add(view => view.Session, session)
            .Add(view => view.Version, "\"v1\"")
            .Add(view => view.Editable, editable));
}
