using TrainingHub.Shared.Catalog.Application.EventHandlers;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate.DomainEvents;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using Moq;
using Xunit;

namespace TrainingHub.DDD.Catalog.Application.Tests.EventHandlers;

/// <summary>
/// Behavior covered for <c>DeleteTrainingWhenTrainerDeletedDomainEventHandler</c>.
/// </summary>
public sealed class DeleteTrainingWhenTrainerDeletedDomainEventHandlerTests
{
    private readonly Mock<ITrainingRepository> _trainingRepository = new();

    private DeleteTrainingWhenTrainerDeletedDomainEventHandler CreateSut() =>
        new(_trainingRepository.Object);

    /// <summary>
    /// Handle, calls get by trainer id async.
    /// </summary>
    [Fact]
    public async Task Handle_CallsGetByTrainerIdAsync()
    {
        var trainer = new TrainerBuilder().Build();
        var domainEvent = new TrainerDeletedDomainEvent(trainer.Id, null);
        _trainingRepository
            .Setup(r => r.GetByTrainerIdAsync(trainer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var sut = CreateSut();
        await sut.Handle(domainEvent, CancellationToken.None);

        _trainingRepository.Verify(
            r => r.GetByTrainerIdAsync(trainer.Id, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    /// <summary>
    /// Handle, calls delete async with retrieved trainings.
    /// </summary>
    [Fact]
    public async Task Handle_CallsDeleteAsyncWithRetrievedTrainings()
    {
        var trainer = new TrainerBuilder().Build();
        var domainEvent = new TrainerDeletedDomainEvent(trainer.Id, null);
        var trainings = new List<Training>();
        _trainingRepository
            .Setup(r => r.GetByTrainerIdAsync(trainer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(trainings);

        var sut = CreateSut();
        await sut.Handle(domainEvent, CancellationToken.None);

        _trainingRepository.Verify(r => r.Delete(trainings), Times.Once);
    }

    /// <summary>
    /// Handle, no trainings found, still calls delete async.
    /// </summary>
    [Fact]
    public async Task Handle_NoTrainingsFound_StillCallsDeleteAsync()
    {
        var trainer = new TrainerBuilder().Build();
        var domainEvent = new TrainerDeletedDomainEvent(trainer.Id, null);
        _trainingRepository
            .Setup(r => r.GetByTrainerIdAsync(trainer.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var sut = CreateSut();
        await sut.Handle(domainEvent, CancellationToken.None);

        _trainingRepository.Verify(
            r => r.Delete(It.Is<IEnumerable<Training>>(c => !c.Any())),
            Times.Once);
    }
}
