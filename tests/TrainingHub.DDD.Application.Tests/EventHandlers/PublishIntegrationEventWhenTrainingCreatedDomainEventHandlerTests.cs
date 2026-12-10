using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Domain.TrainingCatalog.Trainers;
using TrainingHub.Shared.Domain.TrainingCatalog.Trainings;
using TrainingHub.Shared.Domain.TrainingCatalog.Trainings.DomainEvents;
using TrainingHub.TrainingCatalog.Application.EventHandlers;
using Moq;
using Xunit;

namespace TrainingHub.DDD.Application.Tests.EventHandlers;

/// <summary>
/// Behavior covered for <c>PublishIntegrationEventWhenTrainingCreatedDomainEventHandler</c>.
/// </summary>
public sealed class PublishIntegrationEventWhenTrainingCreatedDomainEventHandlerTests
{
    private readonly Mock<IIntegrationEventPublisher> _publisher = new();

    /// <summary>
    /// Handle, publishes the training-created fact, with both identifiers unwrapped.
    /// </summary>
    [Fact]
    public async Task Handle_PublishesTheTrainingCreatedFact_WithBothIdentifiersUnwrapped()
    {
        var trainingId = TrainingId.Generate();
        var trainerId = TrainerId.Generate();

        var sut = new PublishIntegrationEventWhenTrainingCreatedDomainEventHandler(_publisher.Object);
        await sut.Handle(new TrainingCreatedDomainEvent(trainingId, trainerId), CancellationToken.None);

        _publisher.Verify(p => p.PublishAsync(
                new TrainingCreatedIntegrationEvent(trainingId.Value, trainerId.Value),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
