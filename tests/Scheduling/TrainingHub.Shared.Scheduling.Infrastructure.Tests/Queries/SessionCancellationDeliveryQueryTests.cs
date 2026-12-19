using AwesomeAssertions;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>Reads the planned delivery of a canceled session through the stored model.</summary>
public sealed class SessionCancellationDeliveryQueryTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>Reads only the venue name and whether the session was also online.</summary>
    [Theory]
    [InlineData("Onsite", "Brussels Hall", false)]
    [InlineData("Remote", null, true)]
    [InlineData("Hybrid", "Brussels Hall", true)]
    [InlineData("Onsite", null, false)]
    [InlineData("Hybrid", null, false)]
    public async Task ACanceledSession_AnswersTheDeliveryWithoutAccessDetails(
        string mode, string? venueName, bool online)
    {
        var address = Deliveries.Location().Address;
        var location = TrainingLocation.Create(
            address, venueName is null ? null : VenueName.Create(venueName).ShouldBeSuccess()).ShouldBeSuccess();
        var delivery = mode switch
        {
            "Onsite" => DeliveryConfiguration.Create(DeliveryMode.Onsite, location, Deliveries.Seats(10)).ShouldBeSuccess(),
            "Hybrid" => DeliveryConfiguration.Create(
                DeliveryMode.Hybrid, location, Deliveries.Seats(10), Deliveries.RemoteRoom()).ShouldBeSuccess(),
            _ => Deliveries.Remote()
        };
        var planned = Sessions.Published(delivery);
        TrainingSessionPlanningDomainService.Cancel(
            planned.Session, planned.Calendar, SessionCancellation.ByTheSystem(CancellationCause.TrainingWithdrawn, Moments.Now))
            .ShouldBeSuccess();
        await StoreAsync(planned);

        var expected = venueName is null && !online ? null : new SessionCancellationDelivery(venueName, online);
        (await AskAsync(planned.Session.Id)).Should().Be(expected);
    }

    /// <summary>A session that was not canceled and an unknown session answer nothing.</summary>
    [Fact]
    public async Task NoCanceledSession_AnswersNothing()
    {
        var published = Sessions.Published(Deliveries.Remote());
        await StoreAsync(published);

        (await AskAsync(published.Session.Id)).Should().BeNull();
        (await AskAsync(TrainingSessionId.Generate())).Should().BeNull();
    }

    private async Task StoreAsync(PlannedSession planned)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(planned.Calendar);
        new TrainingSessionRepository(context).Add(planned.Session);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<SessionCancellationDelivery?> AskAsync(TrainingSessionId sessionId)
    {
        await using var context = _store.OpenSession();

        return await new SessionCancellationDeliveryQuery(context).GetByTrainingSessionIdAsync(sessionId.Value);
    }
}
