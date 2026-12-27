using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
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
/// Behavior covered for the four consumers of a seat taken or given back, and the two of a seat
/// changed for one day: the trainer is told, with the participant's name and the seats as the
/// change left them, and the member is sent a confirmation, each in their own language at their own
/// address (ADR 0136, ADR 0143).
/// </summary>
public sealed class EnrollmentNoticeConsumerTests
{
    private static readonly Guid TrainingId = Guid.CreateVersion7();
    private static readonly Guid TrainerId = Guid.CreateVersion7();
    private static readonly Guid ParticipantId = Guid.CreateVersion7();
    private static readonly DateTimeOffset StartsAt = new(2027, 3, 31, 9, 0, 0, TimeSpan.FromHours(2));
    private static readonly SeatNotice Seat = new("Advanced C#", StartsAt, "Onsite", 3, 12);
    private static readonly SeatChangeNotice Change =
        new("Advanced C#", new NoticeSchedule(StartsAt, StartsAt.AddHours(8)), "Remote", 6, 12);

    private readonly Mock<IParticipantAccountQuery> _participants = new();
    private readonly Mock<ITrainerAccountQuery> _trainer = new();
    private readonly Mock<ITrainingTitleQuery> _titles = new();
    private readonly Mock<ITrainerPublicPageQuery> _pages = new();
    private readonly Mock<INotificationComposer> _composer = new(MockBehavior.Strict);
    private readonly List<EmailMessage> _sent = [];
    private readonly Mock<IEmailSender> _emailSender = new();

    /// <summary>Only the separate postponement event can trigger participant mail.</summary>
    [Theory]
    [InlineData("Pending")]
    [InlineData("Accepted")]
    [InlineData("Declined")]
    [InlineData("Expired")]
    [InlineData("Unavailable")]
    [InlineData("Postponed")]
    [InlineData("Withdrawn")]
    [InlineData("TakenBack")]
    [InlineData("ReturnRequested")]
    [InlineData("ReturnAccepted")]
    [InlineData("ReturnDeclined")]
    [InlineData("ReturnExpired")]
    [InlineData("ReturnUnavailable")]
    [InlineData("ReturnWithdrawn")]
    [InlineData("GivenUp")]
    public async Task Replacement_NeverSendsPrivateArrangementsToParticipants(string outcome)
    {
        var sessionId = Guid.CreateVersion7();
        var fact = new TrainerReplacementChangedIntegrationEvent(sessionId, TrainingId, null, null, TrainerId,
            null, outcome, StartsAt);
        var handler = new NotifyPeopleWhenTrainerReplacementChangedIntegrationEventHandler(
            _participants.Object, _trainer.Object, _titles.Object, _composer.Object, _emailSender.Object);

        await handler.HandleAsync(fact, CancellationToken.None);

        _sent.Should().BeEmpty();
        _participants.Verify(query => query.GetByTrainingSessionIdAsync(sessionId, It.IsAny<CancellationToken>()), Times.Never());
    }

    /// <summary>
    /// NOT-52, NOT-53. Whoever must answer is asked, whoever no longer has to is told, and the end of a request
    /// for a class back reaches the trainer who asked. A class given back is confirmed to both. A class given up
    /// is told to its trainer alone.
    /// </summary>
    [Theory]
    [InlineData("Withdrawn", "colleague")]
    [InlineData("TakenBack", "trainer")]
    [InlineData("ReturnRequested", "colleague")]
    [InlineData("ReturnAccepted", "trainer", "colleague")]
    [InlineData("ReturnDeclined", "trainer")]
    [InlineData("ReturnExpired", "trainer")]
    [InlineData("ReturnUnavailable", "trainer")]
    [InlineData("ReturnWithdrawn", "colleague")]
    [InlineData("GivenUp", "trainer")]
    public async Task AClassReturned_IsToldToWhomItConcerns(string outcome, params string[] recipients)
    {
        var colleague = Guid.CreateVersion7();
        TrainerHasAnAccount();
        _trainer.Setup(query => query.GetByTrainerIdAsync(colleague, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrainerAccountDto("colleague@account.example.org", "Grace", "Hopper", "ru"));
        _participants.Setup(query => query.GetByParticipantIdAsync(ParticipantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ParticipantAccountDto("TRAINER@account.example.org", "Alan", "Turing", "fr"));
        _composer.Setup(composer => composer.TrainerReplacement("fr", "Alan Turing", "Advanced C#", outcome, StartsAt))
            .Returns(new Notification("trainer", "body"));
        _composer.Setup(composer => composer.TrainerReplacement("ru", "Grace Hopper", "Advanced C#", outcome, StartsAt))
            .Returns(new Notification("colleague", "body"));

        await new NotifyPeopleWhenTrainerReplacementChangedIntegrationEventHandler(
                _participants.Object, _trainer.Object, _titles.Object, _composer.Object, _emailSender.Object)
            .HandleAsync(new TrainerReplacementChangedIntegrationEvent(Guid.CreateVersion7(), TrainingId, Guid.CreateVersion7(),
                colleague, TrainerId, outcome is "TakenBack" or "GivenUp" ? null : ParticipantId, outcome, StartsAt), CancellationToken.None);

        _sent.Select(message => message.Subject).Should().Equal(recipients);
    }

    /// <summary>
    /// NOT-54. The colleague who held a postponed class reads a text of their own in their language, once, whether
    /// or not the trainer had asked for the class back. The trainer reads what they always did.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APostponedClass_IsToldToTheColleagueWhoHeldIt(bool askedBack)
    {
        var colleague = Guid.CreateVersion7();
        TrainerHasAnAccount();
        _trainer.Setup(query => query.GetByTrainerIdAsync(colleague, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrainerAccountDto("colleague@account.example.org", "Grace", "Hopper", "ru"));
        _composer.Setup(composer => composer.TrainerReplacement("fr", "Alan Turing", "Advanced C#", "Postponed", StartsAt))
            .Returns(new Notification("trainer", "body"));
        _composer.Setup(composer => composer.HeldClassPostponed("ru", "Grace Hopper", "Advanced C#", StartsAt, askedBack))
            .Returns(new Notification("colleague", "body"));

        await PostponeAsync(colleague, askedBack ? Guid.CreateVersion7() : null);

        _sent.Select(message => (message.Recipient, message.Subject)).Should().Equal(
            ("trainer@account.example.org", "trainer"), ("colleague@account.example.org", "colleague"));
    }

    /// <summary>
    /// NOT-54. Nobody held the class, or the fact was stored before the colleague was named: the trainer alone is
    /// told. So it is when the colleague's account is erased.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APostponedClass_WithoutAColleagueToTell_IsToldToItsTrainerAlone(bool erased)
    {
        TrainerHasAnAccount();
        _composer.Setup(composer => composer.TrainerReplacement("fr", "Alan Turing", "Advanced C#", "Postponed", StartsAt))
            .Returns(new Notification("trainer", "body"));

        await PostponeAsync(erased ? Guid.CreateVersion7() : null, null);

        _sent.Should().ContainSingle().Which.Subject.Should().Be("trainer");
    }

    private Task PostponeAsync(Guid? colleague, Guid? question)
        => new NotifyPeopleWhenTrainerReplacementChangedIntegrationEventHandler(
                _participants.Object, _trainer.Object, _titles.Object, _composer.Object, _emailSender.Object)
            .HandleAsync(new TrainerReplacementChangedIntegrationEvent(Guid.CreateVersion7(), TrainingId, question,
                colleague, TrainerId, null, "Postponed", StartsAt), CancellationToken.None);

    /// <summary>NOT-52. A trainer who takes an absence back while its invitation is left to them reads that they teach, and nothing else.</summary>
    [Fact]
    public async Task AnInvitationLeftToTheTrainer_EndsWithoutAnEmail()
    {
        TrainerHasAnAccount();

        await new NotifyPeopleWhenTrainerReplacementChangedIntegrationEventHandler(
                _participants.Object, _trainer.Object, _titles.Object, _composer.Object, _emailSender.Object)
            .HandleAsync(new TrainerReplacementChangedIntegrationEvent(Guid.CreateVersion7(), TrainingId, Guid.CreateVersion7(),
                TrainerId, TrainerId, ParticipantId, "Withdrawn", StartsAt), CancellationToken.None);

        _sent.Should().BeEmpty();
    }

    /// <summary>Records every message sent, and answers the title every test reads.</summary>
    public EnrollmentNoticeConsumerTests()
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
    }

    /// <summary>
    /// An enrollment, is written to the trainer in their language, naming the participant and the
    /// seats now taken.
    /// </summary>
    [Fact]
    public async Task AnEnrollment_IsWrittenToTheTrainer_NamingTheParticipantAndTheSeats()
    {
        TrainerHasAnAccount();
        ParticipantHasAnAccount();
        _composer
            .Setup(composer => composer.ParticipantEnrolledForTheTrainer("fr", "Alan Turing", "Ada Lovelace", Seat))
            .Returns(new Notification("subject", "body"));

        await TrainerOfAnEnrollment().HandleAsync(Enrolled(), CancellationToken.None);

        _sent.Should().ContainSingle().Which.Should().Be(new EmailMessage("trainer@account.example.org", "subject", "body"));
    }

    /// <summary>The trainer receives a departure notice in their language without a conduct alert.</summary>
    [Fact]
    public async Task Leave_NotifiesTheAssignedTrainer()
    {
        TrainerHasAnAccount();
        ParticipantHasAnAccount();
        _composer.Setup(composer => composer.ParticipantLeftForTheTrainer(
                "fr", "Alan Turing", "Ada Lovelace", "Advanced C#", StartsAt))
            .Returns(new Notification("Departure", "Details"));
        var handler = new NotifyTrainerWhenParticipantLeftIntegrationEventHandler(
            _trainer.Object, _participants.Object, _titles.Object, _composer.Object, _emailSender.Object,
            NullLogger<NotifyTrainerWhenParticipantLeftIntegrationEventHandler>.Instance);

        await handler.HandleAsync(new ParticipantLeftIntegrationEvent(
            Guid.CreateVersion7(), Guid.CreateVersion7(), TrainingId, TrainerId, ParticipantId, StartsAt), CancellationToken.None);

        _sent.Should().ContainSingle().Which.Should().Be(
            new EmailMessage("trainer@account.example.org", "Departure", "Details"));
    }

    /// <summary>
    /// NOT-37. The trainer learns who will not attend the class they moved, and the participant reads
    /// a confirmation, each in their language. Whether a share is owed is their seat's to say (FIN-02).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADeclinedClass_IsToldToTheTrainerAndConfirmedToTheParticipant(bool seatHasAPrice)
    {
        TrainerHasAnAccount();
        ParticipantHasAnAccount();
        var member = (await _participants.Object.GetByParticipantIdAsync(ParticipantId, CancellationToken.None))!;
        var fact = new ParticipantDeclinedOccurrenceIntegrationEvent(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), TrainingId, TrainerId, ParticipantId,
            StartsAt, StartsAt.AddHours(3));
        ParticipantHasASeat(fact.EnrollmentId, seatHasAPrice);
        var declined = new NoticeSchedule(StartsAt, StartsAt.AddHours(3));
        _composer.Setup(composer => composer.OccurrenceDeclinedForTheTrainer(
                "fr", "Alan Turing", "Ada Lovelace", "Advanced C#", declined))
            .Returns(new Notification("Declined", "Details"));
        _composer.Setup(composer => composer.OccurrenceDeclineConfirmed(member.Language, "Ada Lovelace", "Advanced C#", declined, seatHasAPrice))
            .Returns(new Notification("Confirmed", "Share"));

        await new NotifyTrainerWhenParticipantDeclinedOccurrenceIntegrationEventHandler(
                _trainer.Object, _participants.Object, _titles.Object, _composer.Object, _emailSender.Object,
                NullLogger<NotifyTrainerWhenParticipantDeclinedOccurrenceIntegrationEventHandler>.Instance)
            .HandleAsync(fact, CancellationToken.None);
        await Confirmation().HandleAsync(fact, CancellationToken.None);
        await Confirmation().HandleAsync(fact with { ParticipantId = Guid.CreateVersion7() }, CancellationToken.None);

        _sent.Should().Equal(
        [
            new EmailMessage("trainer@account.example.org", "Declined", "Details"),
            new EmailMessage(member.EmailAddress, "Confirmed", "Share")
        ], "an account gone since has nobody left to tell");

        NotifyParticipantWhenParticipantDeclinedOccurrenceIntegrationEventHandler Confirmation() =>
            new(_participants.Object, _titles.Object, _composer.Object, _emailSender.Object);
    }

    /// <summary>
    /// NOT-39. The trainer reads the request and an early return, the participant the answer, each in
    /// their language, and an account gone since reads nothing.
    /// </summary>
    [Fact]
    public async Task ABreak_IsToldToWhoeverMustKnowOfIt()
    {
        TrainerHasAnAccount();
        ParticipantHasAnAccount();
        var member = (await _participants.Object.GetByParticipantIdAsync(ParticipantId, CancellationToken.None))!;
        var (enrollment, session, back) = (Guid.CreateVersion7(), Guid.CreateVersion7(), StartsAt.AddDays(14));
        var requested = new ParticipationBreakRequestedIntegrationEvent(
            enrollment, session, TrainingId, TrainerId, ParticipantId, 2, StartsAt, back);
        var decided = new ParticipationBreakDecidedIntegrationEvent(
            enrollment, session, TrainingId, ParticipantId, true, 2, StartsAt, back);
        var returned = new ParticipantReturnedFromBreakIntegrationEvent(
            enrollment, session, TrainingId, TrainerId, ParticipantId, 1, StartsAt);
        var notice = new BreakNotice("Advanced C#", 2, StartsAt, back);
        _composer.Setup(composer => composer.BreakRequestedForTheTrainer("fr", "Alan Turing", "Ada Lovelace", notice, session))
            .Returns(new Notification("Requested", "Dates"));
        _composer.Setup(composer => composer.BreakDecided(member.Language, "Ada Lovelace", notice, true))
            .Returns(new Notification("Approved", "Seat kept"));
        _composer.Setup(composer => composer.ReturnedFromBreakForTheTrainer(
                "fr", "Alan Turing", "Ada Lovelace", "Advanced C#", 1, StartsAt))
            .Returns(new Notification("Returned", "Next class"));
        var request = new NotifyTrainerWhenParticipationBreakRequestedIntegrationEventHandler(
            _trainer.Object, _participants.Object, _titles.Object, _composer.Object, _emailSender.Object,
            NullLogger<NotifyTrainerWhenParticipationBreakRequestedIntegrationEventHandler>.Instance);
        var decision = new NotifyParticipantWhenParticipationBreakDecidedIntegrationEventHandler(
            _participants.Object, _titles.Object, _composer.Object, _emailSender.Object);
        var comeback = new NotifyTrainerWhenParticipantReturnedFromBreakIntegrationEventHandler(
            _trainer.Object, _participants.Object, _titles.Object, _composer.Object, _emailSender.Object,
            NullLogger<NotifyTrainerWhenParticipantReturnedFromBreakIntegrationEventHandler>.Instance);

        await request.HandleAsync(requested, CancellationToken.None);
        await decision.HandleAsync(decided, CancellationToken.None);
        await comeback.HandleAsync(returned, CancellationToken.None);
        var gone = Guid.CreateVersion7();
        await request.HandleAsync(requested with { ParticipantId = gone }, CancellationToken.None);
        await decision.HandleAsync(decided with { ParticipantId = gone }, CancellationToken.None);
        await comeback.HandleAsync(returned with { ParticipantId = gone }, CancellationToken.None);

        _sent.Should().Equal(
            new EmailMessage("trainer@account.example.org", "Requested", "Dates"),
            new EmailMessage(member.EmailAddress, "Approved", "Seat kept"),
            new EmailMessage("trainer@account.example.org", "Returned", "Next class"));
    }

    /// <summary>
    /// NOT-41, NOT-42. Each step of a make-up is written to whoever did not decide it, and an account gone since
    /// reads nothing.
    /// </summary>
    [Theory]
    [InlineData("Requested", false, true)]
    [InlineData("Proposed", true, false)]
    [InlineData("Refused", true, false)]
    [InlineData("Booked", true, true)]
    [InlineData("Canceled", false, true)]
    [InlineData("Moved", true, false)]
    [InlineData("Reopened", true, true)]
    public async Task AMakeUp_IsToldToWhoeverDidNotDecideIt(string step, bool tellsParticipant, bool tellsTrainer)
    {
        TrainerHasAnAccount();
        ParticipantHasAnAccount();
        var member = (await _participants.Object.GetByParticipantIdAsync(ParticipantId, CancellationToken.None))!;
        var enrollment = Guid.CreateVersion7();
        var (host, deadline, last) = (StartsAt.AddDays(6), StartsAt.AddDays(2), StartsAt.AddDays(90));
        var fact = new MakeUpChangedIntegrationEvent(
            Guid.CreateVersion7(), enrollment, TrainingId, ParticipantId, TrainerId, step, StartsAt, host, deadline, last, "Remote");
        var notice = new MakeUpNotice("Advanced C#", step, StartsAt, host, deadline, last, "Remote");
        _composer.Setup(composer => composer.MakeUpChanged(member.Language, "Ada Lovelace", notice, enrollment))
            .Returns(new Notification("Yours", "Participant"));
        _composer.Setup(composer => composer.MakeUpChangedForTheTrainer("fr", "Alan Turing", "Ada Lovelace", notice))
            .Returns(new Notification("Theirs", "Trainer"));
        var participant = new NotifyParticipantWhenMakeUpChangedIntegrationEventHandler(
            _participants.Object, _titles.Object, _composer.Object, _emailSender.Object);
        var trainer = new NotifyTrainerWhenMakeUpChangedIntegrationEventHandler(
            _trainer.Object, _participants.Object, _titles.Object, _composer.Object, _emailSender.Object,
            NullLogger<NotifyTrainerWhenMakeUpChangedIntegrationEventHandler>.Instance);

        foreach (var told in new[] { fact, fact with { ParticipantId = Guid.CreateVersion7() } })
        {
            await participant.HandleAsync(told, CancellationToken.None);
            await trainer.HandleAsync(told, CancellationToken.None);
        }

        _sent.Contains(new EmailMessage(member.EmailAddress, "Yours", "Participant")).Should().Be(tellsParticipant);
        _sent.Contains(new EmailMessage("trainer@account.example.org", "Theirs", "Trainer")).Should().Be(tellsTrainer);
        _sent.Should().HaveCount((tellsParticipant ? 1 : 0) + (tellsTrainer ? 1 : 0));
    }

    /// <summary>The separate alert names the participant and counts entries in the trainer's language.</summary>
    [Fact]
    public async Task ANegativeRecordWarnsOnlyTheTrainerInAdditionToTheUsualNotice()
    {
        TrainerHasAnAccount();
        ParticipantHasAnAccount();
        var fact = Enrolled();
        _composer.Setup(composer => composer.ParticipantEnrolledForTheTrainer("fr", "Alan Turing", "Ada Lovelace", Seat))
            .Returns(new Notification("Enrollment", "Seat"));
        _composer.Setup(composer => composer.NegativeRecordAlert("fr", "Alan Turing", "Ada Lovelace", 2, ParticipantId))
            .Returns(new Notification("History", "Two entries"));

        await TrainerOfAnEnrollment().HandleAsync(fact, CancellationToken.None);
        await Alert(fact, 2).HandleAsync(fact, CancellationToken.None);

        _sent.Should().Equal(
            new EmailMessage("trainer@account.example.org", "Enrollment", "Seat"),
            new EmailMessage("trainer@account.example.org", "History", "Two entries"));
    }

    /// <summary>No email for an empty record, an erased account or a missing participant name.</summary>
    [Theory]
    [InlineData(0, true, true, true)]
    [InlineData(2, false, true, true)]
    [InlineData(2, true, false, false)]
    [InlineData(2, true, true, false)]
    public async Task AnEmptyRecordOrAMissingAccountSuppressesTheAlert(
        int count, bool trainerExists, bool participantExists, bool hasName)
    {
        if (trainerExists)
        {
            TrainerHasAnAccount();
        }

        if (hasName)
        {
            ParticipantHasAnAccount();
        }
        else if (participantExists)
        {
            _participants.Setup(query => query.GetByParticipantIdAsync(ParticipantId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ParticipantAccountDto("ada@example.org", null, null, "en"));
        }

        var fact = Enrolled();
        await Alert(fact, count).HandleAsync(fact, CancellationToken.None);

        _sent.Should().BeEmpty();
        _composer.VerifyNoOtherCalls();
    }

    private AlertTrainerWhenParticipantEnrolledIntegrationEventHandler Alert(ParticipantEnrolledIntegrationEvent fact, int count)
    {
        var clock = new Mock<TimeProvider>();
        clock.Setup(provider => provider.GetUtcNow()).Returns(StartsAt);
        var records = new Mock<INegativeRecordQuery>(MockBehavior.Strict);
        records.Setup(query => query.CountAsync(fact.EnrollmentId, ParticipantId, StartsAt, CancellationToken.None))
            .ReturnsAsync(count);
        return new(records.Object, _trainer.Object, _participants.Object, _composer.Object, _emailSender.Object, clock.Object);
    }

    /// <summary>
    /// A withdrawal, is written to the trainer the same way.
    /// </summary>
    [Fact]
    public async Task AWithdrawal_IsWrittenToTheTrainer_NamingTheParticipantAndTheSeats()
    {
        TrainerHasAnAccount();
        ParticipantHasAnAccount();
        _composer
            .Setup(composer => composer.ParticipantWithdrewForTheTrainer("fr", "Alan Turing", "Ada Lovelace", Seat))
            .Returns(new Notification("subject", "body"));

        await new NotifyTrainerWhenParticipantWithdrewIntegrationEventHandler(
                _trainer.Object, _participants.Object, _titles.Object, _composer.Object, _emailSender.Object,
                NullLogger<NotifyTrainerWhenParticipantWithdrewIntegrationEventHandler>.Instance)
            .HandleAsync(Withdrew(), CancellationToken.None);

        _sent.Should().ContainSingle().Which.Recipient.Should().Be("trainer@account.example.org");
    }

    /// <summary>
    /// A trainer with no account left, or a participant with none, is not written to, and nothing
    /// is retried.
    /// </summary>
    /// <param name="trainerHasOne">Whether the trainer still has an account.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAccountGone_WritesNothing(bool trainerHasOne)
    {
        if (trainerHasOne)
        {
            TrainerHasAnAccount();
        }

        await TrainerOfAnEnrollment().HandleAsync(Enrolled(), CancellationToken.None);

        _sent.Should().BeEmpty();
    }

    /// <summary>
    /// An enrollment, is confirmed to its member in their language, at their address, with how to
    /// get in from their seat as it is read when the notice is sent (ADR 0138).
    /// </summary>
    [Fact]
    public async Task AnEnrollment_IsConfirmedToItsMember()
    {
        ParticipantHasAnAccount();
        var enrolled = Enrolled();
        var access = new Mock<IEnrollmentAccessQuery>();
        access
            .Setup(query => query.GetByEnrollmentIdAsync(enrolled.EnrollmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SessionAccessDto { RemoteUrl = "https://meet.example.org/room" });
        Moved(access, enrolled.EnrollmentId, Guid.CreateVersion7());
        _composer
            .Setup(composer => composer.EnrollmentConfirmed(
                "en", "Ada Lovelace", Seat, new AccessNotice(null, null, null, null, null, "https://meet.example.org/room", null),
                new[] { MovedClass }))
            .Returns(new Notification("subject", "body"));

        await new NotifyParticipantWhenParticipantEnrolledIntegrationEventHandler(
                _participants.Object, access.Object, _titles.Object, _composer.Object, _emailSender.Object)
            .HandleAsync(enrolled, CancellationToken.None);

        _sent.Should().ContainSingle().Which.Should().Be(new EmailMessage("ada@example.org", "subject", "body"));
    }

    /// <summary>
    /// A withdrawal, is confirmed to its member; a member whose account is gone is sent nothing. The
    /// email states what the withdrawal gives back, or that it gives nothing back, and is silent on a
    /// transfer or a free session (NOT-17).
    /// </summary>
    /// <param name="accountLeft">Whether the member still has an account.</param>
    /// <param name="answered">Whether the withdrawal is one a refund is spoken of for.</param>
    /// <param name="refundDue">What the member is owed, in euros including VAT.</param>
    [Theory]
    [InlineData(true, true, 544.5)]
    [InlineData(true, true, null)]
    [InlineData(true, false, null)]
    [InlineData(false, true, 544.5)]
    public async Task AWithdrawal_IsConfirmedToItsMember_WhileTheyHaveAnAccount(bool accountLeft, bool answered, double? refundDue)
    {
        if (accountLeft)
        {
            ParticipantHasAnAccount();
        }

        var withdrew = Withdrew();
        var amount = (decimal?)refundDue;
        var refunds = new Mock<IEnrollmentRefundQuery>();
        refunds.Setup(query => query.FindOnWithdrawalAsync(withdrew.EnrollmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(answered ? new EnrollmentRefundDto(amount, null, false) : null);
        _composer
            .Setup(composer => composer.WithdrawalConfirmed(
                "en", "Ada Lovelace", Seat, answered ? new WithdrawalRefundNotice(amount) : null))
            .Returns(new Notification("subject", "body"));

        await new NotifyParticipantWhenParticipantWithdrewIntegrationEventHandler(
                _participants.Object, _titles.Object, refunds.Object, _composer.Object, _emailSender.Object)
            .HandleAsync(withdrew, CancellationToken.None);

        _sent.Should().HaveCount(accountLeft ? 1 : 0);
    }

    /// <summary>
    /// ENR-53. A seat taken or given back while every occurrence awaits a new date reaches the
    /// trainer and the member without a start, so that no notice names a day, and the member's
    /// confirmation carries the access as it is read then: none (ADR 0186).
    /// </summary>
    [Fact]
    public async Task ASeatChangedWhileEveryOccurrenceAwaitsANewDate_ReachesEveryNoticeWithoutAStart()
    {
        TrainerHasAnAccount();
        ParticipantHasAnAccount();
        var pending = Seat with { StartsAt = null };
        var enrolled = Enrolled() with { StartsAt = null };
        var withdrew = Withdrew() with { StartsAt = null };
        _composer.Setup(composer => composer.ParticipantEnrolledForTheTrainer("fr", "Alan Turing", "Ada Lovelace", pending))
            .Returns(new Notification("enrolled", "for the trainer"));
        _composer.Setup(composer => composer.ParticipantWithdrewForTheTrainer("fr", "Alan Turing", "Ada Lovelace", pending))
            .Returns(new Notification("withdrew", "for the trainer"));
        _composer.Setup(composer => composer.EnrollmentConfirmed("en", "Ada Lovelace", pending, null, Array.Empty<MovedClassNotice>()))
            .Returns(new Notification("enrolled", "for the member"));
        _composer.Setup(composer => composer.WithdrawalConfirmed("en", "Ada Lovelace", pending, null))
            .Returns(new Notification("withdrew", "for the member"));

        await TrainerOfAnEnrollment().HandleAsync(enrolled, CancellationToken.None);
        await new NotifyParticipantWhenParticipantEnrolledIntegrationEventHandler(
                _participants.Object, NothingMoved(), _titles.Object, _composer.Object, _emailSender.Object)
            .HandleAsync(enrolled, CancellationToken.None);
        await new NotifyTrainerWhenParticipantWithdrewIntegrationEventHandler(
                _trainer.Object, _participants.Object, _titles.Object, _composer.Object, _emailSender.Object,
                NullLogger<NotifyTrainerWhenParticipantWithdrewIntegrationEventHandler>.Instance)
            .HandleAsync(withdrew, CancellationToken.None);
        await new NotifyParticipantWhenParticipantWithdrewIntegrationEventHandler(
                _participants.Object, _titles.Object, Mock.Of<IEnrollmentRefundQuery>(), _composer.Object, _emailSender.Object)
            .HandleAsync(withdrew, CancellationToken.None);

        _sent.Should().Equal(
            new EmailMessage("trainer@account.example.org", "enrolled", "for the trainer"),
            new EmailMessage("ada@example.org", "enrolled", "for the member"),
            new EmailMessage("trainer@account.example.org", "withdrew", "for the trainer"),
            new EmailMessage("ada@example.org", "withdrew", "for the member"));
    }

    /// <summary>
    /// A change of seat for one day, is written to the trainer in their language, naming the
    /// participant, the day, the seat held on it now and the room as the change left it; a trainer
    /// or a participant whose account is gone is written nothing (ADR 0143).
    /// </summary>
    /// <param name="participantHasAnAccount">Whether the participant still has an account to name.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AChangeOfSeat_IsWrittenToTheTrainer_WhileBothHaveAnAccount(bool participantHasAnAccount)
    {
        TrainerHasAnAccount();
        if (participantHasAnAccount)
        {
            ParticipantHasAnAccount();
        }

        _composer
            .Setup(composer => composer.ParticipantChangedSeatForTheTrainer("fr", "Alan Turing", "Ada Lovelace", Change))
            .Returns(new Notification("subject", "body"));

        await new NotifyTrainerWhenParticipantChangedSeatIntegrationEventHandler(
                _trainer.Object, _participants.Object, _titles.Object, _composer.Object, _emailSender.Object,
                NullLogger<NotifyTrainerWhenParticipantChangedSeatIntegrationEventHandler>.Instance)
            .HandleAsync(ChangedSeat(), CancellationToken.None);

        _sent.Should().BeEquivalentTo(participantHasAnAccount
            ? [new EmailMessage("trainer@account.example.org", "subject", "body")]
            : Array.Empty<EmailMessage>());
    }

    /// <summary>
    /// A change of seat for one day, is confirmed to its participant in their language, at their
    /// address, with the instant until which the seat of that day may change again: forty-eight
    /// hours before the day begins (ADR 0143). A participant whose account is gone is sent nothing.
    /// </summary>
    /// <param name="accountLeft">Whether the participant still has an account.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AChangeOfSeat_IsConfirmedToItsParticipant_WhileTheyHaveAnAccount(bool accountLeft)
    {
        if (accountLeft)
        {
            ParticipantHasAnAccount();
        }

        _composer
            .Setup(composer => composer.SeatChangeConfirmed("en", "Ada Lovelace", Change, StartsAt.AddHours(-48), null))
            .Returns(new Notification("subject", "body"));

        await new NotifyParticipantWhenParticipantChangedSeatIntegrationEventHandler(
                _participants.Object, _titles.Object, NothingMoved(), _composer.Object, _emailSender.Object)
            .HandleAsync(ChangedSeat(), CancellationToken.None);

        _sent.Should().BeEquivalentTo(accountLeft
            ? [new EmailMessage("ada@example.org", "subject", "body")]
            : Array.Empty<EmailMessage>());
    }

    /// <summary>
    /// ENR-63. A seat taken in the room of a class held elsewhere is confirmed with that place, and
    /// may be given up until the class starts. A seat given up inside the last forty-eight hours can
    /// no longer be taken back, so the confirmation promises nothing.
    /// </summary>
    [Fact]
    public async Task AChangeOfSeat_OnAClassHeldElsewhere_NamesItsPlaceAndItsOwnDeadline()
    {
        ParticipantHasAnAccount();
        var backToTheRoom = ChangedSeat();
        var late = ChangedSeat() with { ChangedAt = StartsAt.AddHours(-3) };
        var access = new Mock<IEnrollmentAccessQuery>();
        Moved(access, backToTheRoom.EnrollmentId, backToTheRoom.TrainingOccurrenceId);
        access.Setup(query => query.GetMovedClassesAsync(late.EnrollmentId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _composer.Setup(composer => composer.SeatChangeConfirmed("en", "Ada Lovelace", Change, StartsAt, MovedClass.Access))
            .Returns(new Notification("moved", "until it starts"));
        _composer.Setup(composer => composer.SeatChangeConfirmed("en", "Ada Lovelace", Change, null, null))
            .Returns(new Notification("late", "no way back"));
        var consumer = new NotifyParticipantWhenParticipantChangedSeatIntegrationEventHandler(
            _participants.Object, _titles.Object, access.Object, _composer.Object, _emailSender.Object);

        await consumer.HandleAsync(backToTheRoom, CancellationToken.None);
        await consumer.HandleAsync(late, CancellationToken.None);

        _sent.Should().Equal(
            new EmailMessage("ada@example.org", "moved", "until it starts"),
            new EmailMessage("ada@example.org", "late", "no way back"));
    }

    private static readonly MovedClassNotice MovedClass = new(
        new NoticeSchedule(StartsAt, StartsAt.AddHours(8)),
        new AccessNotice("Annex", "Rue Haute 3", "1000", "Brussels", null, null, null));

    private static void Moved(Mock<IEnrollmentAccessQuery> access, Guid enrollmentId, Guid occurrenceId) =>
        access.Setup(query => query.GetMovedClassesAsync(enrollmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new MovedClassDto(occurrenceId, MovedClass)]);

    private static IEnrollmentAccessQuery NothingMoved()
    {
        var access = new Mock<IEnrollmentAccessQuery>();
        access.Setup(query => query.GetMovedClassesAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        return access.Object;
    }

    private static ParticipantChangedSeatIntegrationEvent ChangedSeat() =>
        new(Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            TrainingId,
            TrainerId,
            ParticipantId,
            "Onsite",
            "Remote",
            6,
            12,
            StartsAt,
            StartsAt.AddHours(8),
            StartsAt.AddDays(-10));

    private NotifyTrainerWhenParticipantEnrolledIntegrationEventHandler TrainerOfAnEnrollment() =>
        new(_trainer.Object, _participants.Object, _titles.Object, _composer.Object, _emailSender.Object,
            NullLogger<NotifyTrainerWhenParticipantEnrolledIntegrationEventHandler>.Instance);

    private static ParticipantEnrolledIntegrationEvent Enrolled() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), TrainingId, TrainerId, ParticipantId, "Onsite", 3, 12, StartsAt);

    private static ParticipantWithdrewIntegrationEvent Withdrew() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), TrainingId, TrainerId, ParticipantId, "Onsite", 3, 12, StartsAt);

    private void TrainerHasAnAccount() =>
        _trainer
            .Setup(query => query.GetByTrainerIdAsync(TrainerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TrainerAccountDto("trainer@account.example.org", "Alan", "Turing", "fr"));

    private void ParticipantHasAnAccount() =>
        _participants
            .Setup(query => query.GetByParticipantIdAsync(ParticipantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "en"));

    private void ParticipantHasASeat(Guid enrollmentId, bool hasAPrice) =>
        _participants
            .Setup(query => query.GetByEnrollmentIdAsync(enrollmentId, ParticipantId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "en") { SeatHasAPrice = hasAPrice });

    private void TheTrainerHasAPublicPage(bool hasAPage) =>
        _pages
            .Setup(query => query.FindWithPublicPageAsync(
                It.Is<IReadOnlyCollection<Guid>>(asked => asked.SequenceEqual(new[] { TrainerId })),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(hasAPage ? new HashSet<Guid> { TrainerId } : []);

    /// <summary>
    /// Only the participant receives a refusal and erasure stops delivery. Whether a refund is owed is
    /// their seat's to say (FIN-02).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARefusalGoesOnlyToTheParticipant(bool seatHasAPrice)
    {
        TheTrainerHasAPublicPage(true);
        var fact = new EnrollmentRefusedIntegrationEvent(
            Guid.CreateVersion7(), Guid.CreateVersion7(), TrainingId, TrainerId, ParticipantId);
        var consumer = new NotifyParticipantWhenEnrollmentRefusedIntegrationEventHandler(
            _participants.Object, _titles.Object, _pages.Object, _composer.Object, _emailSender.Object);

        await consumer.HandleAsync(fact, CancellationToken.None);
        _sent.Should().BeEmpty();

        ParticipantHasASeat(fact.EnrollmentId, seatHasAPrice);
        _composer.Setup(composer => composer.EnrollmentRefused("en", "Ada Lovelace", "Advanced C#", TrainerId, seatHasAPrice))
            .Returns(new Notification("subject", "body"));
        await consumer.HandleAsync(fact, CancellationToken.None);
        _sent.Should().ContainSingle().Which.Should().Be(new EmailMessage("ada@example.org", "subject", "body"));
    }

    /// <summary>
    /// A trainer with no public page when the refusal is delivered is not named to the composer, so the
    /// notice has no way to write to them. The participant is told all the same (ENR-107, ADR 0208).
    /// </summary>
    [Fact]
    public async Task ARefusalByATrainerWithoutAPublicPage_IsStillAnnounced_WithoutAWayToWriteToThem()
    {
        var fact = new EnrollmentRefusedIntegrationEvent(
            Guid.CreateVersion7(), Guid.CreateVersion7(), TrainingId, TrainerId, ParticipantId);
        ParticipantHasASeat(fact.EnrollmentId, hasAPrice: true);
        TheTrainerHasAPublicPage(false);
        Guid? named = Guid.Empty;
        _composer
            .Setup(composer => composer.EnrollmentRefused("en", "Ada Lovelace", "Advanced C#", It.IsAny<Guid?>(), true))
            .Callback<string?, string, string?, Guid?, bool>((_, _, _, trainerId, _) => named = trainerId)
            .Returns(new Notification("subject", "body"));

        await new NotifyParticipantWhenEnrollmentRefusedIntegrationEventHandler(
                _participants.Object, _titles.Object, _pages.Object, _composer.Object, _emailSender.Object)
            .HandleAsync(fact, CancellationToken.None);

        named.Should().BeNull("a link to a trainer without a public page leads nowhere");
        _sent.Should().ContainSingle().Which.Should().Be(new EmailMessage("ada@example.org", "subject", "body"));
    }

    /// <summary>
    /// The page is asked for when the notice is delivered, and an answer that fails sends nothing: the
    /// outbox delivers the refusal again (ADR 0208).
    /// </summary>
    [Fact]
    public async Task ARefusal_WhoseTrainersPageCannotBeAskedFor_SendsNothing()
    {
        var fact = new EnrollmentRefusedIntegrationEvent(
            Guid.CreateVersion7(), Guid.CreateVersion7(), TrainingId, TrainerId, ParticipantId);
        ParticipantHasASeat(fact.EnrollmentId, hasAPrice: true);
        _composer
            .Setup(composer => composer.EnrollmentRefused("en", "Ada Lovelace", "Advanced C#", It.IsAny<Guid?>(), true))
            .Returns(new Notification("subject", "body"));
        _pages
            .Setup(query => query.FindWithPublicPageAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException());

        var delivery = () => new NotifyParticipantWhenEnrollmentRefusedIntegrationEventHandler(
                _participants.Object, _titles.Object, _pages.Object, _composer.Object, _emailSender.Object)
            .HandleAsync(fact, CancellationToken.None);

        await delivery.Should().ThrowAsync<TimeoutException>();
        _sent.Should().BeEmpty();
    }

    /// <summary>A retry after erasure, release, rejoining or expiry cannot revive an old invitation.</summary>
    [Fact]
    public async Task InviteMember_OnlyDeliversTheSameLiveReservation()
    {
        var fact = new SeatOfferedIntegrationEvent(Guid.CreateVersion7(), Guid.CreateVersion7(), ParticipantId);
        var entries = new Mock<IWaitingEntryQuery>();
        var clock = new Mock<TimeProvider>();
        var now = StartsAt.AddDays(-4);
        var deadline = now.AddHours(24);
        clock.Setup(provider => provider.GetUtcNow()).Returns(now);
        var consumer = new InviteMemberWhenSeatOfferedIntegrationEventHandler(
            _participants.Object, _titles.Object, entries.Object, clock.Object, _composer.Object, _emailSender.Object);
        var entry = new WaitingEntryDto
        {
            Id = fact.WaitingEntryId,
            TrainingId = TrainingId,
            AmountIncludingVat = 100m,
            ExpiresAt = deadline,
            Occurrences = [new() { StartsAt = StartsAt, EndsAt = StartsAt.AddHours(2) }]
        };

        await consumer.HandleAsync(fact, CancellationToken.None);
        ParticipantHasAnAccount();
        await consumer.HandleAsync(fact, CancellationToken.None);
        entries.Setup(query => query.GetAsync(fact.TrainingSessionId, ParticipantId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(entry);
        await consumer.HandleAsync(fact with { WaitingEntryId = Guid.CreateVersion7() }, CancellationToken.None);
        _sent.Should().BeEmpty();

        _composer.Setup(composer => composer.SeatOffered("en", "Ada Lovelace", "Advanced C#",
                new SeatOfferDetails(fact.TrainingSessionId, entry.Id, StartsAt, 100m, deadline)))
            .Returns(new Notification("subject", "body"));
        await consumer.HandleAsync(fact, CancellationToken.None);
        clock.Setup(provider => provider.GetUtcNow()).Returns(deadline);
        await consumer.HandleAsync(fact, CancellationToken.None);

        _sent.Should().ContainSingle().Which.Should().Be(new EmailMessage("ada@example.org", "subject", "body"));
    }

    /// <summary>
    /// WAI-10, WAI-13. The email knows which seat it offers, because silence does not cost the same: an ordinary one,
    /// one held before the opening, or a late invitation to somebody who may never have waited.
    /// </summary>
    /// <param name="late">Whether the trainer invited the member after enrollment closed.</param>
    /// <param name="beforeTheOpening">Whether the seat is held before enrollment opens to everybody.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task InviteMember_TellsALateInvitationFromAnOfferToAWaitingMember(bool late, bool beforeTheOpening)
    {
        ParticipantHasAnAccount();
        var fact = new SeatOfferedIntegrationEvent(Guid.CreateVersion7(), Guid.CreateVersion7(), ParticipantId);
        var now = StartsAt.AddDays(-40);
        DateTimeOffset? opening = beforeTheOpening ? now.AddDays(10) : null;
        var clock = new Mock<TimeProvider>();
        clock.Setup(provider => provider.GetUtcNow()).Returns(now);
        var entries = new Mock<IWaitingEntryQuery>();
        entries.Setup(query => query.GetAsync(fact.TrainingSessionId, ParticipantId, now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WaitingEntryDto
            {
                Id = fact.WaitingEntryId,
                TrainingId = TrainingId,
                AmountIncludingVat = 100m,
                ExpiresAt = now.AddDays(1),
                LateInvitation = late,
                OpensToEverybodyAt = opening,
                Occurrences = [new() { StartsAt = StartsAt, EndsAt = StartsAt.AddHours(2) }]
            });
        _composer.Setup(composer => composer.SeatOffered("en", "Ada Lovelace", "Advanced C#", It.IsAny<SeatOfferDetails>()))
            .Returns(new Notification("subject", "body"));

        await new InviteMemberWhenSeatOfferedIntegrationEventHandler(
                _participants.Object, _titles.Object, entries.Object, clock.Object, _composer.Object, _emailSender.Object)
            .HandleAsync(fact, CancellationToken.None);

        _composer.Verify(composer => composer.SeatOffered("en", "Ada Lovelace", "Advanced C#",
            new SeatOfferDetails(fact.TrainingSessionId, fact.WaitingEntryId, StartsAt, 100m, now.AddDays(1))
            {
                LateInvitation = late,
                OpensToEverybodyAt = opening
            }), Times.Once);
        _sent.Should().ContainSingle();
    }

    /// <summary>
    /// ENR-55. An offered seat names the first start that still stands, and none while every
    /// occurrence awaits a new date: a former slot is offered to nobody as the day the session
    /// begins (ADR 0186).
    /// </summary>
    /// <param name="everyDayPostponed">Whether the second day lost its date as well.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InviteMember_NamesTheFirstStartThatStillStands(bool everyDayPostponed)
    {
        ParticipantHasAnAccount();
        var fact = new SeatOfferedIntegrationEvent(Guid.CreateVersion7(), Guid.CreateVersion7(), ParticipantId);
        var now = StartsAt.AddDays(-4);
        var deadline = now.AddHours(24);
        var clock = new Mock<TimeProvider>();
        clock.Setup(provider => provider.GetUtcNow()).Returns(now);
        var entries = new Mock<IWaitingEntryQuery>();
        entries.Setup(query => query.GetAsync(fact.TrainingSessionId, ParticipantId, now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WaitingEntryDto
            {
                Id = fact.WaitingEntryId,
                TrainingId = TrainingId,
                AmountIncludingVat = 100m,
                ExpiresAt = deadline,
                Occurrences =
                [
                    new() { StartsAt = StartsAt, EndsAt = StartsAt.AddHours(2), Postponed = true },
                    new() { StartsAt = StartsAt.AddDays(1), EndsAt = StartsAt.AddDays(1).AddHours(2), Postponed = everyDayPostponed }
                ]
            });
        DateTimeOffset? firstStartThatStands = everyDayPostponed ? null : StartsAt.AddDays(1);
        _composer.Setup(composer => composer.SeatOffered("en", "Ada Lovelace", "Advanced C#",
                new SeatOfferDetails(fact.TrainingSessionId, fact.WaitingEntryId, firstStartThatStands, 100m, deadline)))
            .Returns(new Notification("subject", "body"));

        await new InviteMemberWhenSeatOfferedIntegrationEventHandler(
                _participants.Object, _titles.Object, entries.Object, clock.Object, _composer.Object, _emailSender.Object)
            .HandleAsync(fact, CancellationToken.None);

        _sent.Should().ContainSingle().Which.Should().Be(new EmailMessage("ada@example.org", "subject", "body"));
    }
}
