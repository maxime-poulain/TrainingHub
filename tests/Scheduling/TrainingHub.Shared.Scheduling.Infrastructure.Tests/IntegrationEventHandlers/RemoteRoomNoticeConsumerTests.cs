using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Queries;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.IntegrationEventHandlers;

/// <summary>
/// Behavior covered for the consumer that tells the remote room's participants it changed: each
/// one, in their language, at their address, with the room read when the notice is sent, and
/// nobody once the session is over (ADR 0139).
/// </summary>
public sealed class RemoteRoomNoticeConsumerTests
{
    private static readonly Guid SessionId = Guid.CreateVersion7();
    private static readonly Guid TrainingId = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2027, 3, 31, 8, 0, 0, TimeSpan.Zero);

    private readonly Mock<IRemoteRoomQuery> _rooms = new();
    private readonly Mock<IParticipantAccountQuery> _participants = new();
    private readonly Mock<ITrainingTitleQuery> _titles = new();
    private readonly Mock<INotificationComposer> _composer = new(MockBehavior.Strict);
    private readonly Mock<IEmailSender> _emailSender = new();
    private readonly List<EmailMessage> _sent = [];

    /// <summary>Records every message sent, and answers the title and the remote participants.</summary>
    public RemoteRoomNoticeConsumerTests()
    {
        _emailSender
            .Setup(sender => sender.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .Callback<EmailMessage, CancellationToken>((message, _) => _sent.Add(message))
            .Returns(Task.CompletedTask);
        _titles
            .Setup(query => query.FindTitlesAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { TrainingId })),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string> { [TrainingId] = "Advanced C#" });
        _participants
            .Setup(query => query.GetRemoteByTrainingSessionIdAsync(SessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr"),
                new ParticipantAccountDto("grace@example.org", null, null, null)
            ]);
    }

    /// <summary>
    /// A changed room, is written to each remote participant in their language, with the room as
    /// it is read when the notice is sent.
    /// </summary>
    [Fact]
    public async Task AChangedRoom_IsWrittenToEachRemoteParticipant()
    {
        TheRoomIs(new RemoteRoomDto("https://meet.example.org/room-2", "Code 4521", Now.AddHours(8)));
        var room = new AccessNotice(null, null, null, null, null, "https://meet.example.org/room-2", "Code 4521");
        _composer
            .Setup(composer => composer.RemoteRoomChanged("fr", "Ada Lovelace", "Advanced C#", room))
            .Returns(new Notification("sujet", "corps"));
        _composer
            .Setup(composer => composer.RemoteRoomChanged(null, "grace@example.org", "Advanced C#", room))
            .Returns(new Notification("subject", "body"));

        await Consumer().HandleAsync(Changed(), CancellationToken.None);

        _sent.Should().Equal(
            new EmailMessage("ada@example.org", "sujet", "corps"),
            new EmailMessage("grace@example.org", "subject", "body"));
    }

    /// <summary>
    /// A session over, or a room no longer there to join, writes to nobody.
    /// </summary>
    /// <param name="over">Whether the session is over, rather than without a room.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NoRoomLeftToJoin_WritesToNobody(bool over)
    {
        TheRoomIs(over ? new RemoteRoomDto("https://meet.example.org/room-2", null, Now) : null);

        await Consumer().HandleAsync(Changed(), CancellationToken.None);

        _sent.Should().BeEmpty();
    }

    /// <summary>
    /// A room nobody joins remotely, writes to nobody and asks no title.
    /// </summary>
    [Fact]
    public async Task NobodyInTheRoom_WritesToNobody()
    {
        TheRoomIs(new RemoteRoomDto("https://meet.example.org/room-2", null, Now.AddHours(8)));
        _participants
            .Setup(query => query.GetRemoteByTrainingSessionIdAsync(SessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        await Consumer().HandleAsync(Changed(), CancellationToken.None);

        _sent.Should().BeEmpty();
        _titles.VerifyNoOtherCalls();
    }

    private static TrainingSessionRemoteAccessChangedIntegrationEvent Changed() => new(SessionId, TrainingId);

    private void TheRoomIs(RemoteRoomDto? room) =>
        _rooms
            .Setup(query => query.GetByTrainingSessionIdAsync(SessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(room);

    private NotifyRemoteParticipantsWhenTrainingSessionRemoteAccessChangedIntegrationEventHandler Consumer() =>
        new(_rooms.Object, _participants.Object, _titles.Object, _composer.Object, _emailSender.Object, new FixedClock(Now));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
