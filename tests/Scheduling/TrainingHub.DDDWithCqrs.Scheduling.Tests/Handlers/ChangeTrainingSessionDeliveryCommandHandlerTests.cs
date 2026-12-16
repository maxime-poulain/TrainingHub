using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeDelivery;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Factories;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// <see cref="ChangeTrainingSessionDeliveryCommandHandler"/>, judged on what a second session reads back.
/// </summary>
public sealed class ChangeTrainingSessionDeliveryCommandHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>A hybrid delivery is stored with both of its sides.</summary>
    [Fact]
    public async Task ToAHybridOne_StoresBothSides()
    {
        var sessionId = await ADraftAsync();

        (await _fixture.SendAsync(AHybridDelivery(sessionId))).ShouldBeSuccess();

        var stored = (await _fixture.ReadSessionAsync(sessionId))!.Delivery!;
        stored.Mode.Should().Be(DeliveryMode.Hybrid);
        stored.Location!.Address.City.Should().Be("Brussels");
        stored.OnsiteCapacity!.Seats.Should().Be(12);
        stored.RemoteAccess!.Url.Should().Be(new Uri("https://meet.example.com/session"));
        stored.RemoteCapacity!.Seats.Should().Be(20);
    }

    /// <summary>A mode the domain does not spell is refused by name, and nothing is written.</summary>
    [Fact]
    public async Task InAModeNobodyKnows_IsRefusedAndWritesNothing()
    {
        var sessionId = await ADraftAsync();

        var result = await _fixture.SendAsync(new ChangeTrainingSessionDeliveryCommand
        {
            TrainingSessionId = sessionId,
            Mode = "Online",
            RemoteRoom = new RemoteAccessParts { Url = "https://meet.example.com/session" }
        });

        result.ShouldContainError(TrainingSessionErrorCodes.UnknownDeliveryMode);
        (await _fixture.ReadSessionAsync(sessionId))!.Delivery.Should().BeNull();
    }

    /// <summary>An onsite delivery sent without its place is the domain's refusal, passed through.</summary>
    [Fact]
    public async Task OnsiteWithoutAPlace_IsRefused()
    {
        var sessionId = await ADraftAsync();

        var result = await _fixture.SendAsync(new ChangeTrainingSessionDeliveryCommand
        {
            TrainingSessionId = sessionId,
            Mode = DeliveryMode.Onsite.Name,
            OnsiteCapacity = 12
        });

        result.ShouldContainError(TrainingSessionErrorCodes.InvalidDelivery);
    }

    /// <summary>A version the caller did not read is a conflict, and nothing is written.</summary>
    [Fact]
    public async Task OnAVersionThatIsNotTheStoredOne_IsAConcurrencyConflict()
    {
        var sessionId = await ADraftAsync();

        var result = await _fixture.SendAsync(AHybridDelivery(sessionId, expectedVersion: [1, 2, 3, 4, 5, 6, 7, 8]));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.ReadSessionAsync(sessionId))!.Delivery.Should().BeNull();
    }

    /// <summary>A session that is somebody else's is not found, and stays untouched.</summary>
    [Fact]
    public async Task OfSomebodyElsesSession_IsNotFound()
    {
        var sessionId = await ADraftAsync();
        _fixture.SignInAsAnotherTrainer();

        var result = await _fixture.SendAsync(AHybridDelivery(sessionId));

        result.ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.ReadSessionAsync(sessionId))!.Delivery.Should().BeNull();
    }

    /// <summary>A save that lost a race is a conflict, not an exception.</summary>
    [Fact]
    public async Task WhenTheSaveLosesARace_IsAConcurrencyConflict()
    {
        var sessionId = await ADraftAsync();

        var result = await _fixture.SendAsync(
            AHybridDelivery(sessionId),
            saveFails: new ConcurrencyConflictException("Lost.", new InvalidOperationException()));

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
    }

    private async Task<Guid> ADraftAsync()
    {
        var command = new CreateTrainingSessionCommand { TrainingId = _fixture.ATrainingOwnedBy(_fixture.Caller) };
        Result creationResult = await _fixture.SendAsync(command);
        creationResult.ShouldBeSuccess();

        return command.TrainingSessionId;
    }

    // The database these tests run against generates no row version, so a draft's is empty.
    private static ChangeTrainingSessionDeliveryCommand AHybridDelivery(Guid sessionId, byte[]? expectedVersion = null)
        => new()
        {
            TrainingSessionId = sessionId,
            Mode = DeliveryMode.Hybrid.Name,
            Place = new TrainingLocationParts
            {
                VenueName = "Residence Palace",
                Street = "Rue de la Loi 16",
                PostalCode = "1000",
                City = "Brussels"
            },
            OnsiteCapacity = 12,
            RemoteRoom = new RemoteAccessParts { Url = "https://meet.example.com/session" },
            RemoteCapacity = 20,
            ExpectedVersion = expectedVersion ?? []
        };
}
