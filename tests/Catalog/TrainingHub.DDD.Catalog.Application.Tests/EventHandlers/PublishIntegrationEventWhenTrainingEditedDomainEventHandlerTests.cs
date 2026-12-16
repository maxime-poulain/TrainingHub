using TrainingHub.Shared;
using TrainingHub.Shared.Catalog.Application.EventHandlers;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.DomainEvents;
using Moq;
using Xunit;

namespace TrainingHub.DDD.Catalog.Application.Tests.EventHandlers;

/// <summary>
/// Behavior covered for <c>PublishIntegrationEventWhenTrainingEditedDomainEventHandler</c>.
/// </summary>
/// <remarks>
/// Asserts the edited fact stays an edited fact on the wire: the type in the verification is what
/// keeps a well-meaning merge of "created" and "edited" into one message from passing unnoticed.
/// </remarks>
public sealed class PublishIntegrationEventWhenTrainingEditedDomainEventHandlerTests
{
    private readonly Mock<IIntegrationEventPublisher<IUnitOfWork>> _publisher = new();

    /// <summary>
    /// Handle, publishes the training-edited fact, not the created one.
    /// </summary>
    [Fact]
    public async Task Handle_PublishesTheTrainingEditedFact_NotTheCreatedOne()
    {
        var trainingId = TrainingId.Generate();
        var trainerId = TrainerId.Generate();

        var sut = new PublishIntegrationEventWhenTrainingEditedDomainEventHandler(_publisher.Object);
        await sut.Handle(new TrainingEditedDomainEvent(trainingId, trainerId), CancellationToken.None);

        _publisher.Verify(p => p.PublishAsync(
                new TrainingEditedIntegrationEvent(trainingId.Value, trainerId.Value),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
