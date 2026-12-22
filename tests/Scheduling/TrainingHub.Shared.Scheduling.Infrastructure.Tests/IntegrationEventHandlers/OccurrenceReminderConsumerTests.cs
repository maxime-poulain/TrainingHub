using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Queries;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.IntegrationEventHandlers;

/// <summary>
/// Behavior covered for the consumer that reminds a participant of an occurrence: what it says is
/// read when it writes, and it writes nothing when there is nothing left to attend (ADR 0140).
/// </summary>
public sealed class OccurrenceReminderConsumerTests
{
    private static readonly DateTimeOffset StartsAt = new(2027, 3, 31, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = StartsAt.AddHours(-24);
    private static readonly TrainingOccurrenceReminderDueIntegrationEvent Due = new(
        Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
        Guid.CreateVersion7(), Guid.CreateVersion7(), StartsAt);

    private static readonly SessionAccessDto Access = new() { RemoteUrl = "https://meet.example.org/room" };
    private static readonly OccurrenceReminderDto Occurrence = new(StartsAt, StartsAt.AddHours(3), 2, 3, "Remote", Access);

    private readonly Mock<IOccurrenceReminderQuery> _occurrences = new();
    private readonly Mock<IParticipantAccountQuery> _participants = new();
    private readonly Mock<ITrainerAccountQuery> _trainers = new();
    private readonly Mock<ITrainingTitleQuery> _titles = new();
    private readonly Mock<INotificationComposer> _composer = new(MockBehavior.Strict);
    private readonly Mock<IEmailSender> _emailSender = new();
    private readonly List<EmailMessage> _sent = [];

    /// <summary>Records every message sent, and answers the participant, the title and the trainer.</summary>
    public OccurrenceReminderConsumerTests()
    {
        _emailSender
            .Setup(sender => sender.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .Callback<EmailMessage, CancellationToken>((message, _) => _sent.Add(message))
            .Returns(Task.CompletedTask);
        _participants
            .Setup(query => query.GetByParticipantIdAsync(Due.ParticipantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr"));
        _titles
            .Setup(query => query.FindTitlesAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { Due.TrainingId })),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string> { [Due.TrainingId] = "Advanced C#" });
        _trainers
            .Setup(query => query.GetByTrainerIdAsync(Due.TrainerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrainerAccountDto("alan@example.org", "Alan", "Turing", "en"));
    }

    /// <summary>
    /// A reminder due, is written to the participant in their language, with the occurrence as it
    /// stands, the way in from their seat and the trainer's name.
    /// </summary>
    [Fact]
    public async Task AReminderDue_IsWrittenToTheParticipant_WithTheOccurrenceAsItStands()
    {
        TheOccurrenceIs(Occurrence);
        TheReminderIsComposed(trainer: "Alan Turing");

        await Consumer().HandleAsync(Due, CancellationToken.None);

        _sent.Should().ContainSingle().Which.Should().Be(new EmailMessage("ada@example.org", "subject", "body"));
    }

    /// <summary>
    /// A trainer whose account is gone, leaves the reminder without their name, and it is sent.
    /// </summary>
    [Fact]
    public async Task ATrainerWithNoAccountLeft_IsLeftOutOfTheReminder()
    {
        TheOccurrenceIs(Occurrence);
        _trainers
            .Setup(query => query.GetByTrainerIdAsync(Due.TrainerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TrainerAccountDto?)null);
        TheReminderIsComposed(trainer: null);

        await Consumer().HandleAsync(Due, CancellationToken.None);

        _sent.Should().ContainSingle();
    }

    /// <summary>
    /// Nothing left to attend, writes nothing: the enrollment ended, the session was canceled or
    /// the occurrence removed (nothing is read), the occurrence moved since, or it has started.
    /// </summary>
    /// <param name="what">What happened since the reminder was found due.</param>
    [Theory]
    [InlineData("gone")]
    [InlineData("moved")]
    [InlineData("started")]
    public async Task NothingLeftToAttend_WritesNothing(string what)
    {
        TheOccurrenceIs(what switch
        {
            "gone" => null,
            "moved" => Occurrence with { StartsAt = StartsAt.AddDays(5), EndsAt = StartsAt.AddDays(5).AddHours(3) },
            _ => Occurrence,
        });

        await Consumer(what == "started" ? StartsAt : Now).HandleAsync(Due, CancellationToken.None);

        _sent.Should().BeEmpty();
        _participants.VerifyNoOtherCalls();
    }

    /// <summary>
    /// A participant whose account is gone, is not written to.
    /// </summary>
    [Fact]
    public async Task AParticipantWithNoAccountLeft_IsNotWrittenTo()
    {
        TheOccurrenceIs(Occurrence);
        _participants
            .Setup(query => query.GetByParticipantIdAsync(Due.ParticipantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ParticipantAccountDto?)null);

        await Consumer().HandleAsync(Due, CancellationToken.None);

        _sent.Should().BeEmpty();
    }

    /// <summary>
    /// A delivery that fails, fails the consumer, so the outbox retries it; the retry sends the
    /// reminder once.
    /// </summary>
    [Fact]
    public async Task AFailedDelivery_IsReportedToTheOutbox_AndItsRetrySendsOnce()
    {
        TheOccurrenceIs(Occurrence);
        TheReminderIsComposed(trainer: "Alan Turing");
        _emailSender
            .SetupSequence(sender => sender.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("The relay is down."))
            .Returns(Task.CompletedTask);

        var firstAttempt = () => Consumer().HandleAsync(Due, CancellationToken.None);

        await firstAttempt.Should().ThrowAsync<InvalidOperationException>("a swallowed failure would settle the delivery unsent");
        await Consumer().HandleAsync(Due, CancellationToken.None);
        _emailSender.Verify(
            sender => sender.SendAsync(new EmailMessage("ada@example.org", "subject", "body"), It.IsAny<CancellationToken>()),
            Times.Exactly(2),
            "one attempt that failed and one that went through");
    }

    private void TheOccurrenceIs(OccurrenceReminderDto? occurrence) =>
        _occurrences
            .Setup(query => query.GetByEnrollmentIdAsync(Due.EnrollmentId, Due.TrainingOccurrenceId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(occurrence);

    private void TheReminderIsComposed(string? trainer) =>
        _composer
            .Setup(composer => composer.OccurrenceReminder(
                "fr",
                "Ada Lovelace",
                new OccurrenceReminderNotice(
                    "Advanced C#", new NoticeSchedule(StartsAt, StartsAt.AddHours(3)), "Remote", 2, 3, trainer),
                new AccessNotice(null, null, null, null, null, "https://meet.example.org/room", null)))
            .Returns(new Notification("subject", "body"));

    private RemindParticipantWhenTrainingOccurrenceReminderDueIntegrationEventHandler Consumer(DateTimeOffset? now = null) =>
        new(_occurrences.Object, _participants.Object, _trainers.Object, _titles.Object, _composer.Object, _emailSender.Object,
            new FixedClock(now ?? Now));

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>Only a still-current invitation reaches the account, in its recorded language.</summary>
    [Fact]
    public async Task Reconfirmation_RechecksTheInvitationBeforeWritingInTheParticipantsLanguage()
    {
        var query = new Mock<IReconfirmationQuery>();
        var fact = new EnrollmentReconfirmationDueIntegrationEvent(Due.EnrollmentId, Guid.NewGuid());
        query.SetupSequence(port => port.FindAsync(fact.EnrollmentId, fact.FirstScheduleId, Now, CancellationToken.None))
            .ReturnsAsync(new ReconfirmationDto(Due.ParticipantId, "Advanced C#", StartsAt))
            .ReturnsAsync((ReconfirmationDto?)null);
        _composer.Setup(composer => composer.ReconfirmationInvitation("fr", "Ada Lovelace", "Advanced C#", StartsAt))
            .Returns(new Notification("subject", "body"));
        var handler = new InviteParticipantWhenEnrollmentReconfirmationDueIntegrationEventHandler(
            query.Object, _participants.Object, _composer.Object, _emailSender.Object, new FixedClock(Now));

        await handler.HandleAsync(fact, CancellationToken.None);
        await handler.HandleAsync(fact, CancellationToken.None);

        _sent.Should().ContainSingle().Which.Should().Be(new EmailMessage("ada@example.org", "subject", "body"));
    }
}
