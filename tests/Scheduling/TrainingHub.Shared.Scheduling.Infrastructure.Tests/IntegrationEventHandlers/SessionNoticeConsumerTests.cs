using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Queries;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.IntegrationEventHandlers;

/// <summary>
/// Behavior covered for the four consumers that tell people about a session: its participants of
/// a cancellation and of a moved day, its trainer of a cancellation the system decided (ADR 0132),
/// and the colleagues who were still to teach one of its classes (NOT-55).
/// </summary>
/// <remarks>
/// Two things are pinned, as for the Catalog's notices. Each participant is written to at their own
/// address, in the language read beside it (ADR 0091). And what is written is the composer's,
/// handed the cause or the reason and never anything else.
/// </remarks>
public sealed class SessionNoticeConsumerTests
{
    private static readonly Guid SessionId = Guid.CreateVersion7();
    private static readonly Guid TrainingId = Guid.CreateVersion7();
    private static readonly Guid TrainerId = Guid.CreateVersion7();
    private static readonly DateTimeOffset StartsAt = new(2027, 3, 31, 9, 0, 0, TimeSpan.FromHours(2));

    private readonly Mock<IParticipantAccountQuery> _participants = new();
    private readonly Mock<ITrainerAccountQuery> _trainer = new();
    private readonly Mock<ITrainingTitleQuery> _titles = new();
    private readonly Mock<ITrainingOfferQuery> _offer = new();
    private readonly Mock<ISessionCancellationDeliveryQuery> _delivery = new();
    private readonly Mock<IEnrollmentRefundQuery> _refunds = new();
    private readonly Mock<IFreedColleagueQuery> _colleagues = new();
    private readonly Mock<INotificationComposer> _composer = new(MockBehavior.Strict);
    private readonly List<EmailMessage> _sent = [];
    private readonly Mock<IEmailSender> _emailSender = new();

    /// <summary>Records every message sent, about a training on offer unless a test says otherwise.</summary>
    public SessionNoticeConsumerTests()
    {
        _emailSender
            .Setup(sender => sender.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .Callback<EmailMessage, CancellationToken>((message, _) => _sent.Add(message))
            .Returns(Task.CompletedTask);
        OnOffer(true);
    }

    /// <summary>
    /// A cancellation, is written to every participant, in their own language and at their own address.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("Hopper")]
    public async Task ACancellation_IsWrittenToEveryParticipant_InTheirOwnLanguage(string? lastNameWithoutFirstName)
    {
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        Holding(
            new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr") { CanceledEnrollmentId = first },
            new ParticipantAccountDto("grace@example.org", null, lastNameWithoutFirstName, null) { CanceledEnrollmentId = second });
        _refunds.Setup(query => query.GetByEnrollmentIdsAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { first, second })), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, EnrollmentRefundDto>
            {
                [first] = new(544.50m, null, false),
                [second] = new(null, null, true)
            });
        Titled("Advanced C#");
        var delivery = new SessionCancellationDelivery("Brussels Hall", true);
        _delivery
            .Setup(query => query.GetByTrainingSessionIdAsync(SessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(delivery);
        _composer
            .Setup(composer => composer.SessionCanceled("fr", "Ada", "Advanced C#", TrainingId, StartsAt, "BelowMinimum", delivery, 544.50m, null))
            .Returns(new Notification("subject fr", "body fr"));
        _composer
            .Setup(composer => composer.SessionCanceled(null, null, "Advanced C#", TrainingId, StartsAt, "BelowMinimum", delivery, null, null))
            .Returns(new Notification("subject en", "body en"));

        await ParticipantsOfACancellation().HandleAsync(Canceled("BelowMinimum", byTheSystem: true), CancellationToken.None);

        _refunds.Verify(query => query.GetByEnrollmentIdsAsync(
            It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
        _delivery.Verify(query => query.GetByTrainingSessionIdAsync(SessionId, It.IsAny<CancellationToken>()), Times.Once);
        _sent.Should().BeEquivalentTo(
        [
            new EmailMessage("ada@example.org", "subject fr", "body fr"),
            new EmailMessage("grace@example.org", "subject en", "body en")
        ]);
    }

    /// <summary>Only the partial amount is included and the existing cancellation email is sent once.</summary>
    [Fact]
    public async Task ACancellation_WithPartialTeaching_UsesTheSingleExistingNotice()
    {
        var id = Guid.CreateVersion7();
        Holding(new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr") { CanceledEnrollmentId = id });
        _refunds.Setup(query => query.GetByEnrollmentIdsAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == id), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, EnrollmentRefundDto> { [id] = new(null, 33.34m, false) });
        Titled("Advanced C#");
        _composer
            .Setup(composer => composer.SessionCanceled("fr", "Ada", "Advanced C#", TrainingId, StartsAt,
                "Other", null, null, 33.34m))
            .Returns(new Notification("subject", "partial refund"));

        await ParticipantsOfACancellation().HandleAsync(Canceled("Other", byTheSystem: false), CancellationToken.None);

        _sent.Should().Equal([new EmailMessage("ada@example.org", "subject", "partial refund")]);
    }

    /// <summary>
    /// A cancellation whose sending fails partway, delivered again, reaches every participant; the
    /// ones already written to may be written to twice, since delivery is at least once (ADR 0025,
    /// ADR 0132).
    /// </summary>
    [Fact]
    public async Task ACancellation_FailingPartway_ReachesEveryoneWhenDeliveredAgain()
    {
        Holding(
            new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr"),
            new ParticipantAccountDto("grace@example.org", null, null, null));
        Titled("Advanced C#");
        _composer
            .Setup(composer => composer.SessionCanceled(It.IsAny<string?>(), It.IsAny<string?>(), "Advanced C#", TrainingId, StartsAt, "BelowMinimum", null, null, null))
            .Returns(new Notification("subject", "body"));
        var relayFailedOnce = false;
        _emailSender
            .Setup(sender => sender.SendAsync(
                It.Is<EmailMessage>(message => message.Recipient == "grace@example.org"), It.IsAny<CancellationToken>()))
            .Callback<EmailMessage, CancellationToken>((message, _) =>
            {
                if (!relayFailedOnce)
                {
                    relayFailedOnce = true;
                    throw new InvalidOperationException("The relay refused the message.");
                }

                _sent.Add(message);
            })
            .Returns(Task.CompletedTask);
        var fact = Canceled("BelowMinimum", byTheSystem: true);

        var firstAttempt = () => ParticipantsOfACancellation().HandleAsync(fact, CancellationToken.None);
        await firstAttempt.Should().ThrowAsync<InvalidOperationException>("a failure is the outbox's to retry");
        await ParticipantsOfACancellation().HandleAsync(fact, CancellationToken.None);

        _sent.Select(message => message.Recipient).Should().BeEquivalentTo(
            ["ada@example.org", "ada@example.org", "grace@example.org"],
            "everyone is told in the end, and the first participant is told again by the second delivery");
    }

    /// <summary>
    /// A cancellation of a session nobody joined, writes to nobody and asks for no title.
    /// </summary>
    [Fact]
    public async Task ACancellation_NobodyJoined_WritesToNobody()
    {
        Holding();

        await ParticipantsOfACancellation().HandleAsync(Canceled("Other", byTheSystem: false), CancellationToken.None);

        _sent.Should().BeEmpty();
        _titles.VerifyNoOtherCalls();
        _offer.VerifyNoOtherCalls();
        _delivery.VerifyNoOtherCalls();
        _refunds.VerifyNoOtherCalls();
    }

    /// <summary>
    /// A cancellation of a training the Catalog no longer holds, is still written, without a title.
    /// </summary>
    [Fact]
    public async Task ACancellation_OfAVanishedTraining_IsWrittenWithoutATitle()
    {
        Holding(new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "en"));
        Titled(null);
        OnOffer(false);
        _composer
            .Setup(composer => composer.SessionCanceled("en", "Ada", null, null, StartsAt, "TrainingWithdrawn", null, null, null))
            .Returns(new Notification("subject", "body"));

        await ParticipantsOfACancellation().HandleAsync(Canceled("TrainingWithdrawn", byTheSystem: true), CancellationToken.None);

        _sent.Should().ContainSingle().Which.Recipient.Should().Be("ada@example.org");
    }

    /// <summary>
    /// A cancellation of a training that still has its title but is not on offer, hands the composer
    /// no page to link to, whatever the cause, and asks the Catalog once for every participant (NOT-18).
    /// </summary>
    /// <param name="cause">Why the session was called off.</param>
    [Theory]
    [InlineData("TrainerUnavailable")]
    [InlineData("BelowMinimum")]
    [InlineData("TrainerWithdrawn")]
    public async Task ACancellation_OfATrainingNotOnOffer_LeavesItsPageOut(string cause)
    {
        Holding(
            new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "en"),
            new ParticipantAccountDto("grace@example.org", "Grace", "Hopper", "en"));
        Titled("Advanced C#");
        OnOffer(false);
        _composer
            .Setup(composer => composer.SessionCanceled("en", It.IsAny<string?>(), "Advanced C#", null, StartsAt, cause, null, null, null))
            .Returns(new Notification("subject", "body"));

        await ParticipantsOfACancellation().HandleAsync(Canceled(cause, byTheSystem: cause != "TrainerUnavailable"), CancellationToken.None);

        _sent.Should().HaveCount(2);
        _offer.Verify(query => query.IsOnOfferAsync(TrainingId, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// A moved day, is written to every participant with both schedules and its reason. Whether
    /// declining leaves a share owed is their seat's to say (FIN-02).
    /// </summary>
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public async Task AMovedDay_IsWrittenToEveryParticipant_WithBothSchedules(bool attends, bool teaches, bool seatHasAPrice)
    {
        var account = Guid.CreateVersion7();
        Attending(new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "ru")
        {
            AccountId = account,
            MayDecline = attends,
            SeatHasAPrice = seatHasAPrice
        });
        Titled("Advanced C#");
        var previous = new NoticeSchedule(StartsAt, StartsAt.AddHours(3));
        var moved = new NoticeSchedule(StartsAt.AddDays(7), StartsAt.AddDays(7).AddHours(3));
        _participants.Setup(query => query.GetOverlappingCommitmentsAsync(
                SessionId, It.IsAny<Guid>(), moved.StartsAt, moved.EndsAt, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OverlappingCommitmentsDto(attends ? [account] : [], teaches ? [TrainerId] : [])
            {
                Travel = new Dictionary<Guid, string> { [account] = "15/60 min" }
            });
        _trainer.Setup(query => query.FindAccountIdsAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, Guid> { [TrainerId] = account });
        _composer
            .Setup(composer => composer.OccurrenceRescheduled("ru", "Ada Lovelace", "Advanced C#", previous, moved, "Unforeseen", attends || teaches, "15/60 min", attends, seatHasAPrice))
            .Returns(new Notification("subject ru", "body ru"));

        await new NotifyParticipantsWhenTrainingOccurrenceRescheduledIntegrationEventHandler(
                _participants.Object, _titles.Object, _trainer.Object, _composer.Object, _emailSender.Object)
            .HandleAsync(
                new TrainingOccurrenceRescheduledIntegrationEvent(
                    SessionId, TrainingId, Guid.CreateVersion7(),
                    previous.StartsAt, previous.EndsAt, moved.StartsAt, moved.EndsAt, "Unforeseen"),
                CancellationToken.None);

        _sent.Should().Equal([new EmailMessage("ada@example.org", "subject ru", "body ru")]);
    }

    /// <summary>
    /// A moved day in a session nobody joined, writes to nobody.
    /// </summary>
    [Fact]
    public async Task AMovedDay_NobodyJoined_WritesToNobody()
    {
        Attending();

        await new NotifyParticipantsWhenTrainingOccurrenceRescheduledIntegrationEventHandler(
                _participants.Object, _titles.Object, _trainer.Object, _composer.Object, _emailSender.Object)
            .HandleAsync(
                new TrainingOccurrenceRescheduledIntegrationEvent(
                    SessionId, TrainingId, Guid.CreateVersion7(), StartsAt, StartsAt, StartsAt, StartsAt, "Planned"),
                CancellationToken.None);

        _sent.Should().BeEmpty();
    }

    /// <summary>
    /// A cancellation the system decided, is written to the trainer's account, and says the
    /// participants are told only when there were any.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACancellationTheSystemDecided_IsWrittenToTheTrainersAccount(bool hadParticipants)
    {
        _trainer
            .Setup(query => query.GetByTrainerIdAsync(TrainerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrainerAccountDto("trainer@account.example.org", "Alan", "Turing", "fr"));
        Titled("Advanced C#");
        Holding(hadParticipants ? [new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr")] : []);
        _composer
            .Setup(composer => composer.SessionCanceledForItsTrainer(
                "fr", "Alan Turing", "Advanced C#", StartsAt, "BelowMinimum", hadParticipants))
            .Returns(new Notification("subject", "body"));

        await TrainerOfACancellation().HandleAsync(Canceled("BelowMinimum", byTheSystem: true), CancellationToken.None);

        _sent.Should().Equal([new EmailMessage("trainer@account.example.org", "subject", "body")]);
    }

    /// <summary>
    /// A cancellation the trainer decided, is not written back to them.
    /// </summary>
    [Fact]
    public async Task ACancellationTheTrainerDecided_IsNotWrittenBackToThem()
    {
        await TrainerOfACancellation().HandleAsync(Canceled("TrainerUnavailable", byTheSystem: false), CancellationToken.None);

        _sent.Should().BeEmpty();
        _trainer.VerifyNoOtherCalls();
    }

    /// <summary>
    /// A trainer with no account left, is not written to, and the delivery does not fail.
    /// </summary>
    [Fact]
    public async Task ATrainerWithNoAccountLeft_IsNotWrittenTo()
    {
        _trainer
            .Setup(query => query.GetByTrainerIdAsync(TrainerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((TrainerAccountDto?)null);

        var deliver = () => TrainerOfACancellation().HandleAsync(Canceled("TrainerWithdrawn", byTheSystem: true), CancellationToken.None);

        await deliver.Should().NotThrowAsync("a trainer who is gone is not a failure a retry could mend");
        _sent.Should().BeEmpty();
    }

    /// <summary>
    /// NOT-55. Whoever canceled the session, each colleague receives one email with all their classes, in their own
    /// language. One whose account is gone is passed over.
    /// </summary>
    [Theory]
    [InlineData("TrainerUnavailable", false)]
    [InlineData("TrainerWithdrawn", true)]
    public async Task ACancellation_IsWrittenOnceToEachColleagueWhoWasStillToTeach(string cause, bool byTheSystem)
    {
        var (first, gone, second) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        DateTimeOffset[] starts = [StartsAt, StartsAt.AddDays(7)];
        Freeing(new FreedColleagueDto(first, starts, true), new FreedColleagueDto(gone, [StartsAt], false),
            new FreedColleagueDto(second, [StartsAt], false));
        AccountOf(first, new TrainerAccountDto("grace@example.org", "Grace", "Hopper", "ru"));
        AccountOf(second, new TrainerAccountDto("alan@example.org", "Alan", "Turing", "fr"));
        Titled("Advanced C#");
        _composer.Setup(composer => composer.HeldClassesCanceled("ru", "Grace Hopper", "Advanced C#", starts, true))
            .Returns(new Notification("subject ru", "body ru"));
        _composer.Setup(composer => composer.HeldClassesCanceled("fr", "Alan Turing", "Advanced C#", new[] { StartsAt }, false))
            .Returns(new Notification("subject fr", "body fr"));

        await ColleaguesOfACancellation().HandleAsync(Canceled(cause, byTheSystem), CancellationToken.None);

        _sent.Should().Equal(
            new EmailMessage("grace@example.org", "subject ru", "body ru"),
            new EmailMessage("alan@example.org", "subject fr", "body fr"));
    }

    /// <summary>NOT-55. A session whose trainer taught every class writes to no colleague.</summary>
    [Fact]
    public async Task ACancellation_WithNoColleagueToTell_WritesToNobody()
    {
        Freeing();

        await ColleaguesOfACancellation().HandleAsync(Canceled("Other", byTheSystem: false), CancellationToken.None);

        _sent.Should().BeEmpty();
        _trainer.VerifyNoOtherCalls();
        _titles.VerifyNoOtherCalls();
    }

    /// <summary>
    /// The four consumers, own stable names.
    /// </summary>
    [Fact]
    public void TheFourConsumers_OwnStableNames()
    {
        ColleaguesOfACancellation().ConsumerName.Should().Be("NotifyColleaguesOfCancellation");
        ParticipantsOfACancellation().ConsumerName.Should().Be("NotifyParticipantsOfCancellation");
        TrainerOfACancellation().ConsumerName.Should().Be("NotifyTrainerOfCancellation");
        new NotifyParticipantsWhenTrainingOccurrenceRescheduledIntegrationEventHandler(
                _participants.Object, _titles.Object, _trainer.Object, _composer.Object, _emailSender.Object)
            .ConsumerName.Should().Be("NotifyParticipantsOfReschedule");
    }

    private NotifyParticipantsWhenTrainingSessionCanceledIntegrationEventHandler ParticipantsOfACancellation() =>
        new(_participants.Object, _titles.Object, _offer.Object, _delivery.Object, _refunds.Object, _composer.Object, _emailSender.Object);

    private NotifyTrainerWhenTrainingSessionCanceledIntegrationEventHandler TrainerOfACancellation() =>
        new(_trainer.Object, _participants.Object, _titles.Object, _composer.Object, _emailSender.Object,
            NullLogger<NotifyTrainerWhenTrainingSessionCanceledIntegrationEventHandler>.Instance);

    private NotifyColleaguesWhenTrainingSessionCanceledIntegrationEventHandler ColleaguesOfACancellation() =>
        new(_colleagues.Object, _trainer.Object, _titles.Object, _composer.Object, _emailSender.Object,
            NullLogger<NotifyColleaguesWhenTrainingSessionCanceledIntegrationEventHandler>.Instance);

    private void Freeing(params FreedColleagueDto[] colleagues) =>
        _colleagues
            .Setup(query => query.GetByTrainingSessionIdAsync(SessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(colleagues);

    private void AccountOf(Guid colleague, TrainerAccountDto account) =>
        _trainer
            .Setup(query => query.GetByTrainerIdAsync(colleague, It.IsAny<CancellationToken>()))
            .ReturnsAsync(account);

    private static TrainingSessionCanceledIntegrationEvent Canceled(string cause, bool byTheSystem) =>
        new(SessionId, TrainingId, TrainerId, cause, byTheSystem, StartsAt);

    private void Holding(params ParticipantAccountDto[] participants) =>
        _participants
            .Setup(query => query.GetByTrainingSessionIdAsync(SessionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(participants);

    private void Attending(params ParticipantAccountDto[] participants) =>
        _participants
            .Setup(query => query.GetForRescheduleAsync(SessionId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(participants);

    private void OnOffer(bool isOnOffer) =>
        _offer
            .Setup(query => query.IsOnOfferAsync(TrainingId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(isOnOffer);

    private void Titled(string? title) =>
        _titles
            .Setup(query => query.FindTitlesAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { TrainingId })),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(title is null
                ? []
                : new Dictionary<Guid, string> { [TrainingId] = title });
}
