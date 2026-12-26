using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Reminders;

/// <summary>
/// NOT-56. Whoever is invited to a survey and has not answered is reminded once, twenty-four hours before it closes
/// (ADR 0221).
/// </summary>
public sealed class FeedbackRemindersTests : IAsyncLifetime
{
    private static readonly DateTimeOffset CompletedAt = Moments.Now.AddDays(31);
    private static readonly DateTimeOffset ClosesAt = CompletedAt.AddDays(14);
    private static readonly DateTimeOffset ADayBefore = ClosesAt.AddHours(-24);

    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// AC-NOT-56. Of three participants, one answered and one attended nothing. The third alone is reminded, from the
    /// exact instant a day before the closing, and never twice.
    /// </summary>
    [Fact]
    public async Task ADayBeforeTheClosing_WhoeverHasNotAnswered_IsRemindedOnce()
    {
        var surveyed = await SurveyedAsync(present: 2);
        await PublishedSessions.AnswerAsync(_store, surveyed, surveyed.Present[0], CompletedAt);

        (await StageAsync(ADayBefore.AddTicks(-1))).Should().BeEmpty("the reminder is due a day before, not earlier");
        (await StageAsync(ADayBefore)).Should().Equal(Reminding(surveyed, surveyed.Present[1]));
        (await StageAsync(ADayBefore.AddMinutes(1))).Should().BeEmpty("the survey is in the ledger");
    }

    /// <summary>A mark corrected to absent before the reminders leave takes the reminder away with the invitation.</summary>
    [Fact]
    public async Task AMarkCorrectedToAbsent_IsNotReminded()
    {
        var surveyed = await SurveyedAsync(present: 2);
        await MarkAbsentAsync(surveyed.Session.Id, surveyed.Present[0].Id);

        (await StageAsync(ADayBefore)).Should().Equal(Reminding(surveyed, surveyed.Present[1]));
    }

    /// <summary>AC-NOT-57. Whoever deleted their answer is reminded like anybody who gave none.</summary>
    [Fact]
    public async Task ADeletedAnswer_IsRemindedLikeNone()
    {
        var surveyed = await SurveyedAsync(present: 1);
        await PublishedSessions.AnswerAsync(_store, surveyed, surveyed.Present[0], CompletedAt);
        await DeleteAnswerAsync(surveyed.Present[0].Id);

        (await StageAsync(ADayBefore)).Should().Equal(Reminding(surveyed, surveyed.Present[0]));
    }

    /// <summary>ENR-120. Whoever had their answer removed can no longer give one, so nothing reminds them.</summary>
    [Fact]
    public async Task ARemovedAnswer_IsNotReminded()
    {
        var surveyed = await SurveyedAsync(present: 1);
        await PublishedSessions.AnswerAsync(_store, surveyed, surveyed.Present[0], CompletedAt, "Idiot.");
        await PublishedSessions.RemoveAnswerAsync(_store, surveyed.Present[0], CompletedAt);

        (await StageAsync(ADayBefore)).Should().BeEmpty();
    }

    /// <summary>
    /// AC-NOT-61. A participant whose right to answer is suspended is not reminded, the others are. Once the suspension has
    /// ended, even at that very instant, they are reminded like anybody.
    /// </summary>
    /// <param name="millisecondsLeft">How long the suspension still lasts when the reminders leave.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public async Task ASuspendedParticipant_IsRemindedOnceTheyMayAnswerAgain(int millisecondsLeft)
    {
        var surveyed = await SurveyedAsync(present: 2);
        await SuspendAsync(surveyed.Present[0], ADayBefore.AddMilliseconds(millisecondsLeft));

        (await StageAsync(ADayBefore)).Should().BeEquivalentTo(
            surveyed.Present.Skip(millisecondsLeft > 0 ? 1 : 0).Select(enrollment => Reminding(surveyed, enrollment)));
    }

    /// <summary>
    /// The reminders of a survey leave once. An answer deleted after they left brings no email back.
    /// </summary>
    [Fact]
    public async Task AnAnswerDeletedOnceTheRemindersLeft_BringsNoneBack()
    {
        var surveyed = await SurveyedAsync(present: 1);
        await PublishedSessions.AnswerAsync(_store, surveyed, surveyed.Present[0], CompletedAt);

        (await StageAsync(ADayBefore)).Should().BeEmpty("everybody answered");
        await DeleteAnswerAsync(surveyed.Present[0].Id);

        (await StageAsync(ADayBefore.AddHours(1))).Should().BeEmpty("the survey was settled with nobody to remind");
    }

    /// <summary>A reminder missed during an outage leaves late, until the survey closes and not from then on.</summary>
    /// <param name="ticksBeforeTheClosing">How long before the closing the host is back.</param>
    /// <param name="reminders">How many reminders leave.</param>
    [Theory]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    public async Task AfterAnOutage_TheReminderLeaves_OnlyWhileTheSurveyIsOpen(long ticksBeforeTheClosing, int reminders)
    {
        await SurveyedAsync(present: 1);

        (await StageAsync(ClosesAt.AddTicks(-ticksBeforeTheClosing))).Should().HaveCount(reminders);
    }

    /// <summary>A batch settles no more surveys than it is asked to, the first to close first, and the next takes the rest.</summary>
    [Fact]
    public async Task ABatch_SettlesNoMoreSurveysThanItIsAskedTo()
    {
        var later = await SurveyedAsync(present: 1, CompletedAt.AddHours(1));
        var sooner = await SurveyedAsync(present: 1);
        var now = ADayBefore.AddHours(1);

        (await StageAsync(now, batchSize: 1)).Should().Equal(Reminding(sooner, sooner.Present[0]));
        (await StageAsync(now, batchSize: 1)).Should().Equal(Reminding(later, later.Present[0]));
        (await StageAsync(now, batchSize: 1)).Should().BeEmpty();
    }

    /// <summary>AC-NOT-58. Two hosts reading the same survey remind of it once: the ledger's key refuses the second save.</summary>
    [Fact]
    public async Task TwoHostsReadingTheSameSurvey_StageItOnce()
    {
        await SurveyedAsync(present: 1);
        await using var first = _store.OpenSession();
        await using var second = _store.OpenSession();
        foreach (var context in new[] { first, second })
        {
            var ledger = new FeedbackReminderLedger(context);
            ledger.Record((await ledger.GetDueAsync(ADayBefore, ClosesAt, 10)).Single(), ADayBefore);
        }

        await new SchedulingUnitOfWork(first).SaveChangesAsync();
        var lost = () => new SchedulingUnitOfWork(second).SaveChangesAsync();

        await lost.Should().ThrowAsync<DbUpdateException>();
        await using var read = _store.OpenSession();
        (await read.FeedbackReminders.SingleAsync()).RecordedOn.Should().Be(ADayBefore);
    }

    /// <summary>
    /// The email goes to the participant in their language, with the training, the page that asks and the deadline.
    /// </summary>
    [Fact]
    public async Task ADeliveredReminder_IsWrittenInTheParticipantsLanguage()
    {
        var surveyed = await SurveyedAsync(present: 1);

        (await DeliverAsync(surveyed, surveyed.Present[0], ADayBefore))
            .Should().ContainSingle().Which.Should().Be(new EmailMessage("ada@example.org", "subject", "body"));
    }

    /// <summary>
    /// AC-NOT-59. The invitation is read again at delivery: an answer, a corrected mark, a suspension, the closing or an
    /// erased account since the staging leaves nobody to write to.
    /// </summary>
    /// <param name="since">What happened between the staging and the delivery.</param>
    [Theory]
    [InlineData("answered")]
    [InlineData("absent")]
    [InlineData("suspended")]
    [InlineData("closed")]
    [InlineData("erased")]
    public async Task OnceThereIsNothingLeftToAsk_NothingIsDelivered(string since)
    {
        var surveyed = await SurveyedAsync(present: 1);
        var enrollment = surveyed.Present[0];
        if (since == "answered")
        {
            await PublishedSessions.AnswerAsync(_store, surveyed, enrollment, ADayBefore);
        }

        if (since == "absent")
        {
            await MarkAbsentAsync(surveyed.Session.Id, enrollment.Id);
        }

        if (since == "suspended")
        {
            await SuspendAsync(enrollment, ADayBefore.AddDays(90));
        }

        (await DeliverAsync(surveyed, enrollment, since == "closed" ? ClosesAt : ADayBefore, account: since != "erased"))
            .Should().BeEmpty();
    }

    private Task<SurveyedSession> SurveyedAsync(int present, DateTimeOffset? completedAt = null)
        => PublishedSessions.SurveyedAsync(_store, TrainerId.Generate(), present, completedAt ?? CompletedAt);

    // The third warning comes ninety days before the end, and the other two just before it.
    private Task SuspendAsync(Enrollment enrollment, DateTimeOffset until)
        => PublishedSessions.WarnAsync(
            _store, enrollment.Participant, until.AddDays(-92), until.AddDays(-91), until.AddDays(-90));

    private static FeedbackReminderDueIntegrationEvent Reminding(SurveyedSession surveyed, Enrollment enrollment)
        => new(enrollment.Id.Value, surveyed.Session.TrainingId.Value);

    private async Task MarkAbsentAsync(TrainingSessionId sessionId, EnrollmentId enrollmentId)
    {
        await using var context = _store.OpenSession();
        var sheets = new AttendanceSheetRepository(context);
        var sheet = (await sheets.GetBySessionAsync(sessionId)).Single();
        sheet.CorrectMarkByAdministrator(enrollmentId, AttendanceMark.Present, AttendanceMark.Absent,
            AttendanceCorrectionReason.Create("Signed register").ShouldBeSuccess(), UserId.Generate(), CompletedAt).ShouldBeSuccess();
        sheets.Update(sheet);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task DeleteAnswerAsync(EnrollmentId enrollmentId)
    {
        await using var context = _store.OpenSession();
        var answers = new FeedbackAnswerRepository(context);
        answers.Delete((await answers.GetByEnrollmentsAsync([enrollmentId])).Single());
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<IReadOnlyList<IntegrationEvent>> StageAsync(DateTimeOffset now, int batchSize = 100)
    {
        var facts = new List<IntegrationEvent>();
        var publisher = new Mock<IIntegrationEventPublisher<ISchedulingUnitOfWork>>();
        publisher.Setup(target => target.PublishAsync(It.IsAny<IntegrationEvent>(), It.IsAny<CancellationToken>()))
            .Callback<IntegrationEvent, CancellationToken>((fact, _) => facts.Add(fact)).Returns(Task.CompletedTask);
        await using var context = _store.OpenSession();
        await new FeedbackReminders(new FeedbackReminderLedger(context), new FeedbackInvitationQuery(context), publisher.Object,
                new SchedulingUnitOfWork(context), new ManualClock(now))
            .StageDueAsync(batchSize);
        return facts;
    }

    private async Task<IReadOnlyList<EmailMessage>> DeliverAsync(
        SurveyedSession surveyed, Enrollment enrollment, DateTimeOffset now, bool account = true)
    {
        var sent = new List<EmailMessage>();
        var sender = new Mock<IEmailSender>();
        sender.Setup(target => target.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .Callback<EmailMessage, CancellationToken>((message, _) => sent.Add(message)).Returns(Task.CompletedTask);
        var participants = new Mock<IParticipantAccountQuery>();
        participants.Setup(query => query.GetByParticipantIdAsync(enrollment.Participant.Value, It.IsAny<CancellationToken>()))
            .ReturnsAsync(account ? new ParticipantAccountDto("ada@example.org", "Ada", "Lovelace", "fr") : null);
        var trainingId = surveyed.Session.TrainingId.Value;
        var titles = new Mock<ITrainingTitleQuery>();
        titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string> { [trainingId] = "Advanced C#" });
        var composer = new Mock<INotificationComposer>();
        composer.Setup(target => target.FeedbackReminder(
                "fr", "Ada Lovelace", "Advanced C#", new FeedbackNotice(enrollment.Id.Value, ClosesAt)))
            .Returns(new Notification("subject", "body"));

        await using var context = _store.OpenSession();
        await new RemindParticipantWhenFeedbackReminderDueIntegrationEventHandler(new FeedbackInvitationQuery(context),
                participants.Object, titles.Object, composer.Object, sender.Object, new ManualClock(now))
            .HandleAsync(Reminding(surveyed, enrollment), CancellationToken.None);
        return sent;
    }
}
