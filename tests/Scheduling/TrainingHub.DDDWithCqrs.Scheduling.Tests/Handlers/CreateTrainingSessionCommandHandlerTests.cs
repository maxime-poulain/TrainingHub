using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Domain;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// <see cref="CreateTrainingSessionCommandHandler"/>, judged on what a second session reads back.
/// </summary>
public sealed class CreateTrainingSessionCommandHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// A session starts as a draft, under the identifier the command minted, and its trainer is
    /// the account that owns the training.
    /// </summary>
    [Fact]
    public async Task ForOnesOwnTraining_StoresADraftOfThatTrainer()
    {
        var command = new CreateTrainingSessionCommand { TrainingId = _fixture.ATrainingOwnedBy(_fixture.Caller) };

        (await _fixture.SendAsync(command)).ShouldBeSuccess();

        var stored = await _fixture.ReadSessionAsync(command.TrainingSessionId);
        stored!.TrainerId.Should().Be(_fixture.Caller);
        stored.TrainingId.Value.Should().Be(command.TrainingId);
        stored.Status.Should().Be(TrainingSessionStatus.Draft);
        stored.Occurrences.Should().BeEmpty();
    }

    /// <summary>A training the Catalog does not know starts no session.</summary>
    [Fact]
    public async Task ForAnUnknownTraining_IsNotFound_AndStoresNothing()
    {
        var command = new CreateTrainingSessionCommand { TrainingId = Guid.NewGuid() };

        (await _fixture.SendAsync(command)).ShouldContainError(ErrorCodes.NotFound);

        (await _fixture.ReadSessionAsync(command.TrainingSessionId)).Should().BeNull();
    }

    /// <summary>A training that is somebody else's answers exactly what an unknown one does.</summary>
    [Fact]
    public async Task ForSomebodyElsesTraining_IsNotFound_AndStoresNothing()
    {
        var command = new CreateTrainingSessionCommand { TrainingId = _fixture.ATrainingOwnedBy(TrainerId.Generate()) };

        (await _fixture.SendAsync(command)).ShouldContainError(ErrorCodes.NotFound);

        (await _fixture.ReadSessionAsync(command.TrainingSessionId)).Should().BeNull();
    }

    /// <summary>
    /// A training that suggests a price starts its new session from it (ADR 0125); one that
    /// suggests none starts a session without a price.
    /// </summary>
    /// <param name="suggests">Whether the training suggests a price.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StartsFromThePriceItsTrainingSuggests(bool suggests)
    {
        var command = new CreateTrainingSessionCommand { TrainingId = _fixture.ATrainingOwnedBy(_fixture.Caller) };
        if (suggests)
        {
            _fixture.SuggestsAPrice(command.TrainingId, 450m, 21);
        }

        (await _fixture.SendAsync(command)).ShouldBeSuccess();

        var stored = await _fixture.ReadSessionAsync(command.TrainingSessionId);
        if (suggests)
        {
            stored!.Price!.AmountExcludingVat.Should().Be(450m);
            stored.Price.VatRate.Should().Be(21);
        }
        else
        {
            stored!.Price.Should().BeNull("a training that suggests nothing leaves the price to the trainer");
        }
    }

    /// <summary>
    /// A suggestion the session's own rules refuse is no suggestion: the draft is still created,
    /// without a price.
    /// </summary>
    [Fact]
    public async Task ASuggestionTheSessionRefuses_StartsNoPrice_AndStillCreatesTheDraft()
    {
        var command = new CreateTrainingSessionCommand { TrainingId = _fixture.ATrainingOwnedBy(_fixture.Caller) };
        _fixture.SuggestsAPrice(command.TrainingId, 450m, 19);

        (await _fixture.SendAsync(command)).ShouldBeSuccess();

        (await _fixture.ReadSessionAsync(command.TrainingSessionId))!.Price.Should().BeNull();
    }
}
