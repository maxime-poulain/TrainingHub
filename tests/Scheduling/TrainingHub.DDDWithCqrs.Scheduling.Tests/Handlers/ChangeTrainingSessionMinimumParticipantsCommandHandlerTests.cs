using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeMinimumParticipants;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// <see cref="ChangeTrainingSessionMinimumParticipantsCommandHandler"/>, judged on what a second
/// session reads back.
/// </summary>
public sealed class ChangeTrainingSessionMinimumParticipantsCommandHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>The threshold is stored.</summary>
    [Fact]
    public async Task StoresTheThreshold()
    {
        var sessionId = await ADraftAsync();

        (await _fixture.SendAsync(Minimum(sessionId, 6))).ShouldBeSuccess();

        (await _fixture.ReadSessionAsync(sessionId))!.MinimumParticipants!.Count.Should().Be(6);
    }

    /// <summary>A threshold of nobody is the domain's refusal, passed through.</summary>
    [Fact]
    public async Task OfZero_IsRefused()
    {
        var sessionId = await ADraftAsync();

        var result = await _fixture.SendAsync(Minimum(sessionId, 0));

        result.ShouldContainError(TrainingSessionErrorCodes.InvalidMinimumParticipants);
        (await _fixture.ReadSessionAsync(sessionId))!.MinimumParticipants.Should().BeNull();
    }

    /// <summary>A version the caller did not read is a conflict, and nothing is written.</summary>
    [Fact]
    public async Task OnAVersionThatIsNotTheStoredOne_IsAConcurrencyConflict()
    {
        var sessionId = await ADraftAsync();

        var result = await _fixture.SendAsync(new ChangeTrainingSessionMinimumParticipantsCommand
        {
            TrainingSessionId = sessionId,
            MinimumParticipants = 6,
            ExpectedVersion = [1, 2, 3, 4, 5, 6, 7, 8]
        });

        result.ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await _fixture.ReadSessionAsync(sessionId))!.MinimumParticipants.Should().BeNull();
    }

    /// <summary>A session that is somebody else's is not found.</summary>
    [Fact]
    public async Task OfSomebodyElsesSession_IsNotFound()
    {
        var sessionId = await ADraftAsync();
        _fixture.SignInAsAnotherTrainer();

        var result = await _fixture.SendAsync(Minimum(sessionId, 6));

        result.ShouldContainError(ErrorCodes.NotFound);
    }

    private async Task<Guid> ADraftAsync()
    {
        var command = new CreateTrainingSessionCommand { TrainingId = _fixture.ATrainingOwnedBy(_fixture.Caller) };
        Result creationResult = await _fixture.SendAsync(command);
        creationResult.ShouldBeSuccess();

        return command.TrainingSessionId;
    }

    // The database these tests run against generates no row version, so a draft's is empty.
    private static ChangeTrainingSessionMinimumParticipantsCommand Minimum(Guid sessionId, int count)
        => new() { TrainingSessionId = sessionId, MinimumParticipants = count };
}
