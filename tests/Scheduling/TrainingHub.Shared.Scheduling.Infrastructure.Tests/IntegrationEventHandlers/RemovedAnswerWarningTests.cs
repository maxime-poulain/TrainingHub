using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.EventHandlers;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.RemovedAnswerAggregate.DomainEvents;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.IntegrationEventHandlers;

/// <summary>NOT-57. From the removal of an answer to the warning its author reads (ADR 0222, ADR 0225).</summary>
public sealed class RemovedAnswerWarningTests
{
    private static readonly Guid Removed = Guid.CreateVersion7();
    private static readonly DateTimeOffset End = new(2027, 5, 30, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid TrainingId = Guid.CreateVersion7();
    private readonly List<EmailMessage> _sent = [];

    /// <summary>The fact names the removed answer and nobody.</summary>
    [Fact]
    public async Task TheFact_NamesTheRemovedAnswerAlone()
    {
        var publisher = new Mock<IIntegrationEventPublisher<ISchedulingUnitOfWork>>();

        await new PublishIntegrationEventWhenAnswerRemovedDomainEventHandler(publisher.Object)
            .Handle(new AnswerRemovedDomainEvent(RemovedAnswerId.Create(Removed)), CancellationToken.None);

        publisher.Verify(target => target.PublishAsync(
            It.Is<IntegrationEvent>(fact => fact.Equals(new AnswerRemovedIntegrationEvent(Removed))), It.IsAny<CancellationToken>()), Times.Once());
    }

    /// <summary>
    /// The author reads the warning in their language at their own address, with what it costs them, the limit and the
    /// training while it is known.
    /// </summary>
    /// <param name="trainingKnown">Whether retention left the session on the warning.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheAuthor_IsWarnedInTheirLanguage(bool trainingKnown)
    {
        await DeliverAsync(new WarnedAuthorDto(
            new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr"), trainingKnown ? TrainingId : null, true,
                new RemovalCostDto(3, End, End)),
            new CommentWarningNotice(trainingKnown ? "Advanced C#" : null, true, 3, 3, End, End));

        _sent.Should().Equal(new EmailMessage("ada@example.org", "warning", "body"));
    }

    /// <summary>An account erased since the removal is not written to.</summary>
    [Fact]
    public async Task AnErasedAuthor_IsNotWritten()
    {
        await DeliverAsync(null, null);

        _sent.Should().BeEmpty();
    }

    private async Task DeliverAsync(WarnedAuthorDto? warned, CommentWarningNotice? expected)
    {
        var participants = new Mock<IParticipantAccountQuery>(MockBehavior.Strict);
        participants.Setup(query => query.GetByRemovedAnswerIdAsync(Removed, It.IsAny<CancellationToken>())).ReturnsAsync(warned);
        var titles = new Mock<ITrainingTitleQuery>();
        titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string> { [TrainingId] = "Advanced C#" });
        var composer = new Mock<INotificationComposer>(MockBehavior.Strict);
        composer.Setup(target => target.CommentRemoved("fr", "Ada Lovelace", expected!)).Returns(new Notification("warning", "body"));
        var sender = new Mock<IEmailSender>();
        sender.Setup(target => target.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .Callback((EmailMessage message, CancellationToken _) => _sent.Add(message)).Returns(Task.CompletedTask);

        await new WarnAuthorWhenAnswerRemovedIntegrationEventHandler(participants.Object, titles.Object, composer.Object, sender.Object)
            .HandleAsync(new AnswerRemovedIntegrationEvent(Removed), CancellationToken.None);
    }
}
