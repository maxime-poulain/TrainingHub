using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Notifications;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Reminders;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Reminders;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Reminders;

/// <summary>
/// NOT-38. A class postponed without a new date is followed up on: its trainer after fourteen days,
/// the administration seven days later, each once, and nobody once a date is set (ADR 0197).
/// </summary>
public sealed class PendingDatesTests : IAsyncLifetime
{
    private static readonly DateTimeOffset PostponedAt = Moments.Now.AddDays(1);

    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>The trainer is asked first, then the administration, each once, at the exact deadlines.</summary>
    [Fact]
    public async Task APostponedClass_ReachesItsTrainer_ThenTheAdministration_OnceEach()
    {
        var session = await PostponedAsync();
        var day = session.OnlyOccurrenceId().Value;

        (await StageAsync(PostponedAt.AddDays(14).AddTicks(-1))).Should().BeEmpty("the trainer has two weeks");
        (await StageAsync(PostponedAt.AddDays(14))).Should().ContainSingle().Which.Should().Be(new NewDateReminderDueIntegrationEvent(
            session.Id.Value, day, session.TrainingId.Value, session.TrainerId.Value, Moments.ScheduleIn(30).StartsAt, PostponedAt));
        (await StageAsync(PostponedAt.AddDays(21).AddTicks(-1))).Should().BeEmpty("the trainer has a week to answer");
        (await StageAsync(PostponedAt.AddDays(21))).Should().ContainSingle().Which.Should().Be(new NewDateEscalationDueIntegrationEvent(
            session.Id.Value, day, session.TrainingId.Value, session.TrainerId.Value, Moments.ScheduleIn(30).StartsAt, PostponedAt));
        (await StageAsync(PostponedAt.AddDays(60))).Should().BeEmpty("both were told");
    }

    /// <summary>A host down for weeks still leaves the trainer a full week before the administration hears of it.</summary>
    [Fact]
    public async Task AfterAnOutage_TheTrainerStillHasAWeek()
    {
        await PostponedAsync();
        var back = PostponedAt.AddDays(40);

        (await StageAsync(back)).Should().ContainSingle().Which.Should().BeOfType<NewDateReminderDueIntegrationEvent>();
        (await StageAsync(back.AddDays(7).AddTicks(-1))).Should().BeEmpty();
        (await StageAsync(back.AddDays(7))).Should().ContainSingle().Which.Should().BeOfType<NewDateEscalationDueIntegrationEvent>();
    }

    /// <summary>
    /// A date set, the class canceled or the whole session canceled ends the follow-up: nothing more
    /// is staged, and a message already staged is written to nobody.
    /// </summary>
    /// <param name="ending">What ends the wait.</param>
    [Theory]
    [InlineData("dated")]
    [InlineData("class")]
    [InlineData("session")]
    public async Task OnceTheWaitEnds_NothingIsStagedNorDelivered(string ending)
    {
        var session = await PostponedAsync(overTwoDays: true);
        var staged = (NewDateReminderDueIntegrationEvent)(await StageAsync(PostponedAt.AddDays(14))).Single();
        var escalated = new NewDateEscalationDueIntegrationEvent(staged.TrainingSessionId, staged.TrainingOccurrenceId,
            staged.TrainingId, staged.TrainerId, staged.StartsAt, staged.PostponedAt);
        (await DeliverAsync(staged, escalated)).Should().Equal("trainer@example.org", "admin@example.org");

        await EndAsync(session.Id, TrainingOccurrenceId.Create(staged.TrainingOccurrenceId), ending);

        (await StageAsync(PostponedAt.AddDays(30))).Should().BeEmpty();
        (await DeliverAsync(staged, escalated)).Should().BeEmpty("a retry finds nobody left to ask");
    }

    /// <summary>A class dated and postponed again starts a new wait of its own.</summary>
    [Fact]
    public async Task AClassPostponedAgain_StartsOver()
    {
        var session = await PostponedAsync(overTwoDays: true);
        var id = session.Occurrences.Single(day => day.PostponedAt is not null).Id;
        (await StageAsync(PostponedAt.AddDays(14))).Should().ContainSingle();
        await EndAsync(session.Id, id, "dated");
        var again = PostponedAt.AddDays(16);
        await ChangeAsync(session.Id, (stored, calendar) =>
            TrainingSessionPlanningDomainService.PostponeWithoutDate(stored, calendar, id, again));

        (await StageAsync(again.AddDays(14).AddTicks(-1))).Should().BeEmpty();
        (await StageAsync(again.AddDays(14))).Should().ContainSingle()
            .Which.Should().BeOfType<NewDateReminderDueIntegrationEvent>().Which.PostponedAt.Should().Be(again);
    }

    /// <summary>Two hosts reading the same batch stage it once: the ledger's key refuses the second save.</summary>
    [Fact]
    public async Task TwoHostsReadingTheSameBatch_StageItOnce()
    {
        await PostponedAsync();
        var now = PostponedAt.AddDays(14);
        await using var first = _store.OpenSession();
        await using var second = _store.OpenSession();
        foreach (var context in new[] { first, second })
        {
            var ledger = new PendingDateLedger(context);
            ledger.Record((await ledger.GetDueAsync(PostponedAt, PostponedAt, 10)).Single(), now);
        }

        await new SchedulingUnitOfWork(first).SaveChangesAsync();
        var lost = () => new SchedulingUnitOfWork(second).SaveChangesAsync();

        await lost.Should().ThrowAsync<DbUpdateException>();
        await using var read = _store.OpenSession();
        (await read.PendingDateFollowUps.CountAsync()).Should().Be(1);
    }

    /// <summary>Nobody to write to is noted, and fails no delivery.</summary>
    [Fact]
    public async Task WithoutAnAccountToTell_NothingIsSent()
    {
        await PostponedAsync();
        var staged = (NewDateReminderDueIntegrationEvent)(await StageAsync(PostponedAt.AddDays(14))).Single();
        var escalated = (NewDateEscalationDueIntegrationEvent)(await StageAsync(PostponedAt.AddDays(21))).Single();

        (await DeliverAsync(staged, escalated, accounts: false)).Should().BeEmpty();
    }

    private async Task<TrainingSession> PostponedAsync(bool overTwoDays = false)
    {
        var (session, calendar) = overTwoDays ? Sessions.PublishedOverTwoDays() : Sessions.Published();
        var id = session.Occurrences.MinBy(day => day.Schedule.StartsAt)!.Id;
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, id, PostponedAt).ShouldBeSuccess();
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        return session;
    }

    private Task EndAsync(TrainingSessionId sessionId, TrainingOccurrenceId id, string ending)
        => ChangeAsync(sessionId, (session, calendar) => ending switch
        {
            "dated" => TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, id, Moments.ScheduleIn(60),
                RescheduleReason.Unforeseen, UserId.Create(Guid.NewGuid()), PostponedAt.AddDays(15)),
            "class" => TrainingSessionPlanningDomainService.CancelOccurrence(
                session, calendar, id, Cancellations.ByTheTrainer(PostponedAt.AddDays(15)), []),
            _ => TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(PostponedAt.AddDays(15)))
        });

    private async Task ChangeAsync(TrainingSessionId sessionId, Func<TrainingSession, TrainerCalendar, TrainingHub.Shared.Common.Results.Result> change)
    {
        await using var context = _store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var calendars = new TrainerCalendarRepository(context);
        var session = (await sessions.GetByIdAsync(sessionId))!;
        var calendar = (await calendars.GetByTrainerIdAsync(session.TrainerId))!;
        change(session, calendar).ShouldBeSuccess();
        sessions.Update(session);
        calendars.Update(calendar);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<IReadOnlyList<IntegrationEvent>> StageAsync(DateTimeOffset now)
    {
        var facts = new List<IntegrationEvent>();
        var publisher = new Mock<IIntegrationEventPublisher<ISchedulingUnitOfWork>>();
        publisher.Setup(target => target.PublishAsync(It.IsAny<IntegrationEvent>(), It.IsAny<CancellationToken>()))
            .Callback<IntegrationEvent, CancellationToken>((fact, _) => facts.Add(fact)).Returns(Task.CompletedTask);
        await using var context = _store.OpenSession();
        await new PendingDates(new PendingDateLedger(context), publisher.Object, new SchedulingUnitOfWork(context), new ManualClock(now))
            .StageDueAsync(100);
        return facts;
    }

    private async Task<IReadOnlyList<string>> DeliverAsync(
        NewDateReminderDueIntegrationEvent reminder, NewDateEscalationDueIntegrationEvent escalation, bool accounts = true)
    {
        var sent = new List<string>();
        var sender = new Mock<IEmailSender>();
        sender.Setup(target => target.SendAsync(It.IsAny<EmailMessage>(), It.IsAny<CancellationToken>()))
            .Callback<EmailMessage, CancellationToken>((message, _) => sent.Add(message.Recipient)).Returns(Task.CompletedTask);
        var trainers = new Mock<ITrainerAccountQuery>();
        trainers.Setup(query => query.GetByTrainerIdAsync(reminder.TrainerId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(accounts ? new TrainerAccountDto("trainer@example.org", "Alan", "Turing", "fr") : null);
        var administration = new Mock<IAdministrationAccountQuery>();
        administration.Setup(query => query.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(accounts ? [new AdministrationAccountDto("admin@example.org", "ru")] : []);
        var titles = new Mock<ITrainingTitleQuery>();
        titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string>());
        var composer = new Mock<INotificationComposer>();
        composer.Setup(target => target.NewDateReminder(
                "fr", "Alan Turing", null, reminder.StartsAt, reminder.PostponedAt, reminder.TrainingSessionId))
            .Returns(new Notification("Reminder", "Details"));
        composer.Setup(target => target.NewDateEscalation("ru", null, escalation.StartsAt, escalation.PostponedAt))
            .Returns(new Notification("Escalation", "Details"));

        await using var context = _store.OpenSession();
        var pending = new PendingDateLedger(context);
        await new RemindTrainerWhenNewDateReminderDueIntegrationEventHandler(pending, trainers.Object, titles.Object, composer.Object,
                sender.Object, NullLogger<RemindTrainerWhenNewDateReminderDueIntegrationEventHandler>.Instance)
            .HandleAsync(reminder, CancellationToken.None);
        await new AlertAdministrationWhenNewDateEscalationDueIntegrationEventHandler(pending, administration.Object, titles.Object,
                composer.Object, sender.Object, NullLogger<AlertAdministrationWhenNewDateEscalationDueIntegrationEventHandler>.Instance)
            .HandleAsync(escalation, CancellationToken.None);
        return sent;
    }
}
