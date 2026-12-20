using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Queries;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.IntegrationEventHandlers;

/// <summary>Notices to the members enrolled when a session changes or ends.</summary>
public sealed class ParticipantNoticeTests
{
    private readonly Mock<IParticipantAccountQuery> _accounts = new(MockBehavior.Strict);
    private readonly Mock<INotificationComposer> _composer = new(MockBehavior.Strict);
    private readonly Mock<IEmailSender> _sender = new();
    private readonly Guid _sessionId = Guid.CreateVersion7();

    /// <summary>The consumer uses the account language without consulting marks or evaluations.</summary>
    [Fact]
    public async Task Completion_ThanksEachParticipantWithoutCertifyingAttendance()
    {
        Holding(
            new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr"),
            new ParticipantAccountDto("grace@example.org", null, null, null),
            new ParticipantAccountDto("other@example.org", null, null, "ru") { CanceledEnrollmentId = Guid.CreateVersion7() });
        _composer.Setup(composer => composer.SessionCompleted("fr", "Ada Lovelace"))
            .Returns(new Notification("subject fr", "body fr"));
        _composer.Setup(composer => composer.SessionCompleted(null, "grace@example.org"))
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

    /// <summary>There is no email when no account remains.</summary>
    [Fact]
    public async Task Completion_NoRemainingAccount_SendsNothing()
    {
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
        Holding(
            new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr") { AccountId = member },
            new ParticipantAccountDto("grace@example.org", null, null, null) { AccountId = other },
            new ParticipantAccountDto("gone@example.org", null, null, "ru") { CanceledEnrollmentId = Guid.CreateVersion7() });
        var move = Rescheduled(1);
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
            _accounts.Object, _composer.Object, _sender.Object)
            .HandleAsync(new TrainingSessionCompletedIntegrationEvent(_sessionId), CancellationToken.None);

    private void Holding(params ParticipantAccountDto[] accounts) =>
        _accounts.Setup(query => query.GetByTrainingSessionIdAsync(_sessionId, CancellationToken.None)).ReturnsAsync(accounts);
}
