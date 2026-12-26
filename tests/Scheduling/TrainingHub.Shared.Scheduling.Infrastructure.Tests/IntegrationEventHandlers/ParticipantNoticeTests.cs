using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.IntegrationEventHandlers;

/// <summary>Notices to the members enrolled when a session changes or ends.</summary>
public sealed class ParticipantNoticeTests
{
    private readonly Mock<IParticipantAccountQuery> _accounts = new(MockBehavior.Strict);
    private readonly Mock<IFeedbackInvitationQuery> _invitations = new();
    private readonly Mock<INotificationComposer> _composer = new(MockBehavior.Strict);
    private readonly Mock<IEmailSender> _sender = new();
    private readonly Guid _sessionId = Guid.CreateVersion7();

    /// <summary>The consumer uses the account language without consulting marks or evaluations.</summary>
    [Fact]
    public async Task Completion_ThanksEachParticipantWithoutCertifyingAttendance()
    {
        Inviting();
        Holding(
            new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr"),
            new ParticipantAccountDto("grace@example.org", null, null, null),
            new ParticipantAccountDto("other@example.org", null, null, "ru") { CanceledEnrollmentId = Guid.CreateVersion7() });
        _composer.Setup(composer => composer.SessionCompleted("fr", "Ada Lovelace", null))
            .Returns(new Notification("subject fr", "body fr"));
        _composer.Setup(composer => composer.SessionCompleted(null, "grace@example.org", null))
            .Returns(new Notification("subject en", "body en"));
        var sent = new List<EmailMessage>();
        _sender.Setup(sender => sender.SendAsync(It.IsAny<EmailMessage>(), CancellationToken.None))
            .Callback<EmailMessage, CancellationToken>((message, _) => sent.Add(message))
            .Returns(Task.CompletedTask);

        await DeliverCompletionAsync();

        sent.Should().BeEquivalentTo(
        [
            new EmailMessage("ada@example.org", "subject fr", "body fr"),
            new EmailMessage("grace@example.org", "subject en", "body en")
        ]);
    }

    /// <summary>
    /// AC-NOT-61. Each participant receives one email. The invitation is added for those the survey invites and who may
    /// answer now, and for nobody else.
    /// </summary>
    [Fact]
    public async Task Completion_AddsTheInvitationForInvitedParticipantsAlone()
    {
        var present = Guid.CreateVersion7();
        var answered = Guid.CreateVersion7();
        var suspended = Guid.CreateVersion7();
        var enrollment = Guid.CreateVersion7();
        var closesAt = Moments.Now.AddDays(14);
        Holding(
            new ParticipantAccountDto("present@example.org", null, null, "fr") { AccountId = present },
            new ParticipantAccountDto("absent@example.org", null, null, null) { AccountId = Guid.CreateVersion7() },
            new ParticipantAccountDto("answered@example.org", null, null, null) { AccountId = answered },
            new ParticipantAccountDto("suspended@example.org", null, null, null) { AccountId = suspended });
        Inviting(
            new FeedbackInvitationDto(enrollment, present, closesAt, false),
            new FeedbackInvitationDto(Guid.CreateVersion7(), answered, closesAt, true),
            new FeedbackInvitationDto(Guid.CreateVersion7(), suspended, closesAt, false, false, closesAt.AddDays(30)));
        _composer.Setup(composer => composer.SessionCompleted("fr", "present@example.org", new FeedbackNotice(enrollment, closesAt)))
            .Returns(new Notification("thanks", "invited"));
        _composer.Setup(composer => composer.SessionCompleted(null, "absent@example.org", null))
            .Returns(new Notification("thanks", "plain"));
        _composer.Setup(composer => composer.SessionCompleted(null, "answered@example.org", null))
            .Returns(new Notification("thanks", "plain"));
        _composer.Setup(composer => composer.SessionCompleted(null, "suspended@example.org", null))
            .Returns(new Notification("thanks", "plain"));
        var sent = new List<(string To, string Body)>();
        _sender.Setup(sender => sender.SendAsync(It.IsAny<EmailMessage>(), CancellationToken.None))
            .Callback<EmailMessage, CancellationToken>((message, _) => sent.Add((message.Recipient, message.Body)))
            .Returns(Task.CompletedTask);

        await DeliverCompletionAsync();

        sent.Should().Equal(("present@example.org", "invited"), ("absent@example.org", "plain"), ("answered@example.org", "plain"),
            ("suspended@example.org", "plain"));
    }

    /// <summary>There is no email when no account remains.</summary>
    [Fact]
    public async Task Completion_NoRemainingAccount_SendsNothing()
    {
        Inviting();
        Holding();

        await DeliverCompletionAsync();

        _sender.VerifyNoOtherCalls();
    }

    /// <summary>A pending cancellation email never makes that account a recipient of the move.</summary>
    [Fact]
    public async Task Reschedule_SimulatesATextForEachConfirmedAccount()
    {
        var member = Guid.CreateVersion7();
        var other = Guid.CreateVersion7();
        var move = Rescheduled(1);
        _accounts.Setup(query => query.GetForRescheduleAsync(_sessionId, move.TrainingOccurrenceId, CancellationToken.None))
            .ReturnsAsync(
            [
                new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr") { AccountId = member },
                new ParticipantAccountDto("grace@example.org", null, null, null) { AccountId = other }
            ]);
        _composer.Setup(composer => composer.RescheduleText("fr", move.PreviousStartsAt, move.NewStartsAt))
            .Returns("notice fr");
        _composer.Setup(composer => composer.RescheduleText(null, move.PreviousStartsAt, move.NewStartsAt))
            .Returns("notice en");
        var sms = new Mock<ISmsSender>();

        await new TextParticipantsWhenTrainingOccurrenceRescheduledIntegrationEventHandler(
            _accounts.Object, _composer.Object, sms.Object, new FixedClock(move.PreviousStartsAt.AddTicks(-1)))
            .HandleAsync(move, CancellationToken.None);

        sms.Verify(sender => sender.SendAsync(member, "notice fr", CancellationToken.None), Times.Once);
        sms.Verify(sender => sender.SendAsync(other, "notice en", CancellationToken.None), Times.Once);
        sms.VerifyNoOtherCalls();
    }

    /// <summary>A delayed delivery cannot warn about an old or new start already reached.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task Reschedule_AtEitherStart_NoLongerSendsATravelWarning(int days)
    {
        var move = Rescheduled(days);
        var now = days < 0 ? move.NewStartsAt : move.PreviousStartsAt;
        var sms = new Mock<ISmsSender>();

        await new TextParticipantsWhenTrainingOccurrenceRescheduledIntegrationEventHandler(
            _accounts.Object, _composer.Object, sms.Object, new FixedClock(now))
            .HandleAsync(move, CancellationToken.None);

        sms.VerifyNoOtherCalls();
        _accounts.VerifyNoOtherCalls();
    }

    /// <summary>The confirmed participant reads the current schedule in the account language.</summary>
    [Fact]
    public async Task Maintenance_EmailsConfirmedParticipants()
    {
        var titleId = Guid.CreateVersion7();
        var start = DateTimeOffset.UnixEpoch.AddDays(1);
        _accounts.Setup(query => query.GetMaintainedSessionAsync(_sessionId, DateTimeOffset.UnixEpoch, CancellationToken.None))
            .ReturnsAsync(new MaintainedSessionDto(titleId, start, [new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr")]));
        var titles = new Mock<ITrainingTitleQuery>(MockBehavior.Strict);
        titles.Setup(query => query.FindTitlesAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == titleId), CancellationToken.None))
            .ReturnsAsync(new Dictionary<Guid, string> { [titleId] = "C#" });
        _composer.Setup(composer => composer.SessionMaintained("fr", "Ada Lovelace", "C#", start))
            .Returns(new Notification("subject", "body"));

        await DeliverMaintenanceAsync(titles.Object);

        _sender.Verify(sender => sender.SendAsync(new EmailMessage("ada@example.org", "subject", "body"), CancellationToken.None), Times.Once);
        _sender.VerifyNoOtherCalls();
    }

    /// <summary>Suppress a delayed notice if the session no longer continues.</summary>
    [Fact]
    public async Task Maintenance_NoLongerCurrent_SendsNothing()
    {
        _accounts.Setup(query => query.GetMaintainedSessionAsync(_sessionId, DateTimeOffset.UnixEpoch, CancellationToken.None))
            .ReturnsAsync((MaintainedSessionDto?)null);

        await DeliverMaintenanceAsync(new Mock<ITrainingTitleQuery>(MockBehavior.Strict).Object);

        _sender.VerifyNoOtherCalls();
    }

    private Task DeliverMaintenanceAsync(ITrainingTitleQuery titles) =>
        new NotifyParticipantsWhenTrainingSessionMaintainedIntegrationEventHandler(
            _accounts.Object, titles, _composer.Object, _sender.Object, new FixedClock(DateTimeOffset.UnixEpoch))
            .HandleAsync(new TrainingSessionMaintainedIntegrationEvent(_sessionId), CancellationToken.None);

    /// <summary>The start is the decision deadline, so neither channel can discard the notice then.</summary>
    [Fact]
    public async Task Postponement_AlertsConfirmedParticipantsEvenAtTheScheduledStart()
    {
        var member = Guid.CreateVersion7();
        var fact = Postponed();
        EligibleFor(fact, new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr") { AccountId = member });
        var titles = new Mock<ITrainingTitleQuery>(MockBehavior.Strict);
        titles.Setup(query => query.FindTitlesAsync(
                It.Is<IReadOnlyCollection<Guid>>(ids => ids.Single() == fact.TrainingId), CancellationToken.None))
            .ReturnsAsync(new Dictionary<Guid, string> { [fact.TrainingId] = "C#" });
        _composer.Setup(composer => composer.OccurrencePostponed("fr", "Ada Lovelace", "C#", fact.StartsAt))
            .Returns(new Notification("subject", "body"));
        _composer.Setup(composer => composer.OccurrencePostponedText("fr", "C#", fact.StartsAt))
            .Returns("notice");
        var sms = new Mock<ISmsSender>();

        await DeliverPostponementAsync(fact, titles.Object, sms.Object);

        _sender.Verify(sender => sender.SendAsync(new EmailMessage("ada@example.org", "subject", "body"), CancellationToken.None), Times.Once);
        _sender.VerifyNoOtherCalls();
        sms.Verify(sender => sender.SendAsync(member, "notice", CancellationToken.None), Times.Once);
        sms.VerifyNoOtherCalls();
    }

    /// <summary>Neither channel sends a stale or unaddressed notice.</summary>
    [Fact]
    public async Task Postponement_WithoutConfirmedAccounts_SendsNothing()
    {
        var fact = Postponed();
        EligibleFor(fact);
        var titles = new Mock<ITrainingTitleQuery>(MockBehavior.Strict);
        var sms = new Mock<ISmsSender>();

        await DeliverPostponementAsync(fact, titles.Object, sms.Object);

        _sender.VerifyNoOtherCalls();
        sms.VerifyNoOtherCalls();
    }

    /// <summary>
    /// NOT-36. A class called off reaches its participants by email and by text, then both trainers
    /// it concerns. Nobody left to tell, on either side, is no failure. Whether a share is owed is the
    /// participant's own seat's to say (FIN-02). Only the colleague who was asked to give the class back reads
    /// that they need not answer (NOT-55).
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ACanceledClass_IsToldToItsParticipantsAndToBothTrainers(bool seatHasAPrice, bool askedBack)
    {
        var member = Guid.CreateVersion7();
        var fact = new TrainingOccurrenceCanceledIntegrationEvent(_sessionId, Guid.CreateVersion7(), Guid.CreateVersion7(),
            Guid.CreateVersion7(), Guid.CreateVersion7(), "VenueUnavailable", DateTimeOffset.UnixEpoch, askedBack);
        var titles = new Mock<ITrainingTitleQuery>();
        titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), CancellationToken.None))
            .ReturnsAsync(new Dictionary<Guid, string> { [fact.TrainingId] = "C#" });
        var trainers = new Mock<ITrainerAccountQuery>();
        trainers.Setup(query => query.GetByTrainerIdAsync(fact.TrainerId, CancellationToken.None))
            .ReturnsAsync(new TrainerAccountDto("alan@example.org", "Alan", "Turing", "en"));
        trainers.Setup(query => query.GetByTrainerIdAsync(fact.AssignedTrainerId, CancellationToken.None))
            .ReturnsAsync(new TrainerAccountDto("grace@example.org", "Grace", "Hopper", "ru"));
        _composer.Setup(composer => composer.OccurrenceCanceled("fr", "Ada Lovelace", "C#", fact.StartsAt, fact.Cause, seatHasAPrice))
            .Returns(new Notification("subject", "body"));
        _composer.Setup(composer => composer.OccurrenceCanceledText("fr", "C#", fact.StartsAt)).Returns("notice");
        _composer.Setup(composer => composer.OccurrenceCanceledForItsTrainer("ru", "Grace Hopper", "C#", fact.StartsAt, fact.Cause, askedBack))
            .Returns(new Notification("trainer", "freed"));
        _composer.Setup(composer => composer.OccurrenceCanceledForItsTrainer("en", "Alan Turing", "C#", fact.StartsAt, fact.Cause, false))
            .Returns(new Notification("trainer", "told"));
        var sms = new Mock<ISmsSender>();
        var read = _accounts.SetupSequence(query => query.GetForOccurrenceCancellationAsync(
            _sessionId, fact.TrainingOccurrenceId, CancellationToken.None));
        foreach (var _ in new[] { "email", "text" })
        {
            read = read.ReturnsAsync(
                [new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr") { AccountId = member, SeatHasAPrice = seatHasAPrice }]);
        }

        read.ReturnsAsync([]).ReturnsAsync([]);

        for (var delivery = 0; delivery < 2; delivery++)
        {
            await new NotifyParticipantsWhenTrainingOccurrenceCanceledIntegrationEventHandler(
                _accounts.Object, titles.Object, _composer.Object, _sender.Object).HandleAsync(fact, CancellationToken.None);
            await new TextParticipantsWhenTrainingOccurrenceCanceledIntegrationEventHandler(
                _accounts.Object, titles.Object, _composer.Object, sms.Object).HandleAsync(fact, CancellationToken.None);
        }

        await new NotifyTrainersWhenTrainingOccurrenceCanceledIntegrationEventHandler(trainers.Object, titles.Object,
                _composer.Object, _sender.Object, NullLogger<NotifyTrainersWhenTrainingOccurrenceCanceledIntegrationEventHandler>.Instance)
            .HandleAsync(fact, CancellationToken.None);

        _sender.Verify(sender => sender.SendAsync(new EmailMessage("ada@example.org", "subject", "body"), CancellationToken.None), Times.Once);
        _sender.Verify(sender => sender.SendAsync(new EmailMessage("grace@example.org", "trainer", "freed"), CancellationToken.None), Times.Once);
        _sender.Verify(sender => sender.SendAsync(new EmailMessage("alan@example.org", "trainer", "told"), CancellationToken.None), Times.Once);
        _sender.VerifyNoOtherCalls();
        sms.Verify(sender => sender.SendAsync(member, "notice", CancellationToken.None), Times.Once);
        sms.VerifyNoOtherCalls();
    }

    /// <summary>
    /// NOT-30. A move reaches each participant expected in the room, with their own journey, and both
    /// trainers; once a later move replaced it, or the class started, nobody is written to. Only a
    /// trainer with accommodation requests to check again is told to look (NOT-45).
    /// </summary>
    /// <param name="requestsToCheck">Whether the assigned trainer has requests to check.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMovedClass_IsToldToItsOnsiteParticipantsAndToBothTrainers(bool requestsToCheck)
    {
        var member = Guid.CreateVersion7();
        var fact = new TrainingOccurrenceVenueChangedIntegrationEvent(_sessionId, Guid.CreateVersion7(), Guid.CreateVersion7(),
            Guid.CreateVersion7(), Guid.CreateVersion7(), DateTimeOffset.UnixEpoch);
        var moved = new MovedClassNotice(new NoticeSchedule(DateTimeOffset.UnixEpoch.AddDays(1), DateTimeOffset.UnixEpoch.AddDays(1).AddHours(2)),
            new AccessNotice("Annex", "Rue Haute 3", "1000", "Brussels", null, null, null));
        var titles = new Mock<ITrainingTitleQuery>();
        titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), CancellationToken.None))
            .ReturnsAsync(new Dictionary<Guid, string> { [fact.TrainingId] = "C#" });
        var trainers = new Mock<ITrainerAccountQuery>();
        trainers.Setup(query => query.GetByTrainerIdAsync(fact.AssignedTrainerId, CancellationToken.None))
            .ReturnsAsync(new TrainerAccountDto("grace@example.org", "Grace", "Hopper", "ru"));
        _accounts.SetupSequence(query => query.GetForVenueChangeAsync(
                _sessionId, fact.TrainingOccurrenceId, fact.ChangedAt, CancellationToken.None))
            .ReturnsAsync(new VenueChangeRecipientsDto(moved, true,
                [new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr") { AccountId = member }]))
            .ReturnsAsync(new VenueChangeRecipientsDto(moved, true, [])
            {
                TrainersWithRequestsToCheck = [requestsToCheck ? fact.AssignedTrainerId : fact.TrainerId]
            })
            .ReturnsAsync((VenueChangeRecipientsDto?)null)
            .ReturnsAsync((VenueChangeRecipientsDto?)null);
        _accounts.Setup(query => query.GetOverlappingCommitmentsAsync(_sessionId, fact.TrainingOccurrenceId,
                moved.Schedule.StartsAt, moved.Schedule.EndsAt, CancellationToken.None))
            .ReturnsAsync(new OverlappingCommitmentsDto([], []) { Travel = new Dictionary<Guid, string> { [member] = "15 min" } });
        _composer.Setup(composer => composer.OccurrenceVenueChanged("fr", "Ada Lovelace", "C#", moved, true, "15 min"))
            .Returns(new Notification("subject", "body"));
        _composer.Setup(composer => composer.OccurrenceVenueChangedForItsTrainer("ru", "Grace Hopper", "C#", moved, requestsToCheck))
            .Returns(new Notification("trainer", "elsewhere"));

        for (var delivery = 0; delivery < 2; delivery++)
        {
            await new NotifyParticipantsWhenTrainingOccurrenceVenueChangedIntegrationEventHandler(
                _accounts.Object, titles.Object, _composer.Object, _sender.Object).HandleAsync(fact, CancellationToken.None);
            await new NotifyTrainersWhenTrainingOccurrenceVenueChangedIntegrationEventHandler(_accounts.Object, trainers.Object, titles.Object,
                    _composer.Object, _sender.Object, NullLogger<NotifyTrainersWhenTrainingOccurrenceVenueChangedIntegrationEventHandler>.Instance)
                .HandleAsync(fact, CancellationToken.None);
        }

        _sender.Verify(sender => sender.SendAsync(new EmailMessage("ada@example.org", "subject", "body"), CancellationToken.None), Times.Once);
        _sender.Verify(sender => sender.SendAsync(new EmailMessage("grace@example.org", "trainer", "elsewhere"), CancellationToken.None), Times.Once);
        _sender.VerifyNoOtherCalls();
        trainers.Verify(query => query.GetByTrainerIdAsync(fact.TrainerId, CancellationToken.None), Times.Once);
    }

    private TrainingOccurrencePostponedIntegrationEvent Postponed() =>
        new(_sessionId, Guid.CreateVersion7(), Guid.CreateVersion7(), DateTimeOffset.UnixEpoch);

    private void EligibleFor(TrainingOccurrencePostponedIntegrationEvent fact, params ParticipantAccountDto[] accounts) =>
        _accounts.Setup(query => query.GetForPostponementAsync(
            _sessionId, fact.TrainingOccurrenceId, fact.StartsAt, CancellationToken.None)).ReturnsAsync(accounts);

    private async Task DeliverPostponementAsync(
        TrainingOccurrencePostponedIntegrationEvent fact,
        ITrainingTitleQuery titles,
        ISmsSender sms)
    {
        await new TextParticipantsWhenTrainingOccurrencePostponedIntegrationEventHandler(
            _accounts.Object, titles, _composer.Object, sms).HandleAsync(fact, CancellationToken.None);
        await new NotifyParticipantsWhenTrainingOccurrencePostponedIntegrationEventHandler(
            _accounts.Object, titles, _composer.Object, _sender.Object).HandleAsync(fact, CancellationToken.None);
    }

    private TrainingOccurrenceRescheduledIntegrationEvent Rescheduled(int days)
    {
        var start = DateTimeOffset.UnixEpoch;
        return new TrainingOccurrenceRescheduledIntegrationEvent(
            _sessionId, Guid.CreateVersion7(), Guid.CreateVersion7(), start, start.AddHours(3),
            start.AddDays(days), start.AddDays(days).AddHours(3), "Unforeseen");
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private Task DeliverCompletionAsync() =>
        new ThankParticipantsWhenTrainingSessionCompletedIntegrationEventHandler(
            _accounts.Object, _invitations.Object, _composer.Object, _sender.Object, new ManualClock(Moments.Now))
            .HandleAsync(new TrainingSessionCompletedIntegrationEvent(_sessionId), CancellationToken.None);

    private void Inviting(params FeedbackInvitationDto[] invitations) =>
        _invitations.Setup(query => query.GetByTrainingSessionIdAsync(_sessionId, Moments.Now, CancellationToken.None))
            .ReturnsAsync(invitations.ToDictionary(invitation => invitation.ParticipantId));

    private void Holding(params ParticipantAccountDto[] accounts) =>
        _accounts.Setup(query => query.GetByTrainingSessionIdAsync(_sessionId, CancellationToken.None)).ReturnsAsync(accounts);
}
