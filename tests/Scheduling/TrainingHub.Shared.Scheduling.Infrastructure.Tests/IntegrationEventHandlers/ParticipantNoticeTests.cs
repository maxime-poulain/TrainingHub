using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Queries;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.IntegrationEventHandlers;

/// <summary>Notices to the members enrolled when a session ends.</summary>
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
