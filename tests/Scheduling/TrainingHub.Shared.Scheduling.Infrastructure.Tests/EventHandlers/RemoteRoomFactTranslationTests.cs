using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.EventHandlers;

/// <summary>
/// How a changed remote room becomes the fact Scheduling publishes: the session and its training,
/// and never the room's address (ADR 0139).
/// </summary>
public sealed class RemoteRoomFactTranslationTests
{
    /// <summary>
    /// A changed remote room, is staged as a fact naming the session and its training.
    /// </summary>
    [Fact]
    public async Task AChangedRemoteRoom_IsPublishedWithTheSessionAndItsTraining()
    {
        IntegrationEvent? published = null;
        var publisher = new Mock<IIntegrationEventPublisher<ISchedulingUnitOfWork>>();
        publisher
            .Setup(candidate => candidate.PublishAsync(It.IsAny<IntegrationEvent>(), It.IsAny<CancellationToken>()))
            .Callback<IntegrationEvent, CancellationToken>((fact, _) => published = fact)
            .Returns(Task.CompletedTask);
        var changed = new RemoteAccessChangedDomainEvent(TrainingSessionId.Generate(), TrainingId.Generate());

        await new PublishIntegrationEventWhenRemoteAccessChangedDomainEventHandler(publisher.Object)
            .Handle(changed, CancellationToken.None);

        published.Should().Be(new TrainingSessionRemoteAccessChangedIntegrationEvent(
            changed.TrainingSessionId.Value,
            changed.TrainingId.Value));
    }
}
