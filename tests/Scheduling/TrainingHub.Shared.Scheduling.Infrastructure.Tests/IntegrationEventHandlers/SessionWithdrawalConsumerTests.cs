using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate.ValueObjects;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Infrastructure.Outbox;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Application.IntegrationEventHandlers;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.IntegrationEventHandlers;

/// <summary>
/// The five consumers through which Scheduling answers another context's facts, run against a
/// database: each one reads the sessions concerned, answers the fact in each, and commits
/// (ADR 0118).
/// </summary>
/// <remarks>
/// What is asserted is what a second session reads, as for the repositories: a consumer that
/// decided well and committed nothing would pass any test that read the objects it held.
/// </remarks>
public sealed class SessionWithdrawalConsumerTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// A deleted training, discards its drafts, cancels its empty sessions and keeps the ones
    /// with participants.
    /// </summary>
    [Fact]
    public async Task ADeletedTraining_DiscardsDraftsCancelsEmptySessionsAndKeepsTheOthers()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var training = TrainingId.Generate();
        var draft = Planned(calendar, training, days: 30, publish: false);
        var empty = Planned(calendar, training, days: 31);
        var attended = Planned(calendar, training, days: 32, enroll: true);
        var otherTraining = Planned(calendar, TrainingId.Generate(), days: 33);
        await StoreAsync(calendar, draft, empty, attended, otherTraining);

        await DeliverAsync(new TrainingDeletedIntegrationEvent(training.Value, Guid.NewGuid()));

        (await ReadAsync(draft.Id)).Should().BeNull("a draft of a training that is gone is discarded");
        (await ReadAsync(empty.Id))!.Status.Should().Be(TrainingSessionStatus.Canceled);
        var kept = (await ReadAsync(attended.Id))!;
        kept.Status.Should().Be(TrainingSessionStatus.Published);
        kept.KeptForItsParticipants.Should().BeTrue();
        (await ReadAsync(otherTraining.Id))!.Status.Should().Be(TrainingSessionStatus.Published);
        (await ReadCalendarAsync(calendar.Id)).Commitments.Select(commitment => commitment.TrainingSessionId)
            .Should().BeEquivalentTo([attended.Id, otherTraining.Id]);
    }

    /// <summary>
    /// A deleted training, delivered twice, leaves what the first delivery left.
    /// </summary>
    [Fact]
    public async Task ADeletedTraining_DeliveredTwice_LeavesWhatTheFirstDeliveryLeft()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var training = TrainingId.Generate();
        var attended = Planned(calendar, training, days: 30, enroll: true);
        await StoreAsync(calendar, attended);
        var fact = new TrainingDeletedIntegrationEvent(training.Value, Guid.NewGuid());

        await DeliverAsync(fact);
        await DeliverAsync(fact);

        (await ReadAsync(attended.Id))!.KeptForItsParticipants.Should().BeTrue();
        (await ReadCalendarAsync(calendar.Id)).Commitments.Should().ContainSingle();
    }

    /// <summary>
    /// A deleted training nobody scheduled, changes nothing and fails nothing.
    /// </summary>
    [Fact]
    public async Task ADeletedTrainingNobodyScheduled_ChangesNothing()
    {
        var deliver = () => DeliverAsync(new TrainingDeletedIntegrationEvent(Guid.NewGuid(), Guid.NewGuid()));

        await deliver.Should().NotThrowAsync();
    }

    /// <summary>
    /// A transferred training, withdraws it from its former owner and spares the new one.
    /// </summary>
    [Fact]
    public async Task ATransferredTraining_WithdrawsItFromTheFormerOwnerAndSparesTheNewOne()
    {
        var former = TrainerCalendar.OpenFor(TrainerId.Generate());
        var current = TrainerCalendar.OpenFor(TrainerId.Generate());
        var training = TrainingId.Generate();
        var formerDraft = Planned(former, training, days: 30, publish: false);
        var formerAttended = Planned(former, training, days: 31, enroll: true);
        var currentSession = Planned(current, training, days: 30);
        await StoreAsync(former, formerDraft, formerAttended);
        await StoreAsync(current, currentSession);

        await DeliverAsync(
            new TrainingTransferredIntegrationEvent(training.Value, Guid.NewGuid(), Guid.NewGuid()),
            owner: current.Id);

        (await ReadAsync(formerDraft.Id)).Should().BeNull();
        (await ReadAsync(formerAttended.Id))!.KeptForItsParticipants.Should().BeTrue(
            "the former owner still delivers what somebody paid for");
        var spared = (await ReadAsync(currentSession.Id))!;
        spared.Status.Should().Be(TrainingSessionStatus.Published);
        spared.KeptForItsParticipants.Should().BeFalse("the training is the new owner's to deliver");
    }

    /// <summary>
    /// An unpublished training, keeps its drafts and cancels its empty sessions.
    /// </summary>
    [Fact]
    public async Task AnUnpublishedTraining_KeepsDraftsAndCancelsEmptySessions()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var training = TrainingId.Generate();
        var draft = Planned(calendar, training, days: 30, publish: false);
        var empty = Planned(calendar, training, days: 31);
        await StoreAsync(calendar, draft, empty);

        await DeliverAsync(new TrainingUnpublishedIntegrationEvent(training.Value, Guid.NewGuid()));

        (await ReadAsync(draft.Id))!.Status.Should().Be(TrainingSessionStatus.Draft);
        (await ReadAsync(empty.Id))!.Status.Should().Be(TrainingSessionStatus.Canceled);
        (await ReadCalendarAsync(calendar.Id)).Commitments.Select(commitment => commitment.TrainingSessionId)
            .Should().BeEquivalentTo([draft.Id], "a draft of a training that may come back keeps its slot");
    }

    /// <summary>A replay cannot create a second notice for a session already kept.</summary>
    [Fact]
    public async Task UnpublishingTwice_StagesOneNoticeForTheMaintainedSession()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var training = TrainingId.Generate();
        var draft = Planned(calendar, training, days: 30, publish: false);
        var empty = Planned(calendar, training, days: 31);
        var kept = Planned(calendar, training, days: 32, enroll: true);
        await StoreAsync(calendar, draft, empty, kept);
        var fact = new TrainingUnpublishedIntegrationEvent(training.Value, Guid.NewGuid());

        await DeliverAsync(fact);
        await DeliverAsync(fact);

        (await ReadAsync(kept.Id))!.KeptForItsParticipants.Should().BeTrue();
        await using var context = _store.OpenSession();
        var message = await context.Set<OutboxMessage>().SingleAsync(row => row.Name == "TrainingSessionMaintained");
        IntegrationEventSerializer.Deserialize(message.Name, message.Version, message.Payload)
            .Should().Be(new TrainingSessionMaintainedIntegrationEvent(kept.Id.Value));
    }

    /// <summary>
    /// A withheld training is answered as an unpublished one: its drafts wait, its empty session is
    /// canceled, and the session with a participant is kept and announced to them once, however
    /// often the fact is delivered. The notice names the session alone: the reason the
    /// administration gave travels on the fact it answers and goes no further (INT-04, NOT-12).
    /// </summary>
    [Fact]
    public async Task AWithheldTraining_IsAnsweredAsAnUnpublishedOne()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var training = TrainingId.Generate();
        var draft = Planned(calendar, training, days: 30, publish: false);
        var empty = Planned(calendar, training, days: 31);
        var attended = Planned(calendar, training, days: 32, enroll: true);
        await StoreAsync(calendar, draft, empty, attended);
        var fact = new TrainingWithheldIntegrationEvent(training.Value, Guid.NewGuid(), "Title", "Misleading claims.");

        await DeliverAsync(fact);
        await DeliverAsync(fact);

        (await ReadAsync(draft.Id))!.Status.Should().Be(TrainingSessionStatus.Draft);
        (await ReadAsync(empty.Id))!.Status.Should().Be(TrainingSessionStatus.Canceled);
        (await ReadAsync(attended.Id))!.KeptForItsParticipants.Should().BeTrue();
        await using var context = _store.OpenSession();
        var message = await context.Set<OutboxMessage>().SingleAsync(row => row.Name == "TrainingSessionMaintained");
        IntegrationEventSerializer.Deserialize(message.Name, message.Version, message.Payload)
            .Should().Be(new TrainingSessionMaintainedIntegrationEvent(attended.Id.Value));
        message.Payload.Should().NotContain("Misleading", "participants are never told why a training was withheld");
    }

    /// <summary>
    /// A session whose participants were already told that it continues is not announced again:
    /// withholding a training its trainer had unpublished stages no second notice (NOT-12).
    /// </summary>
    [Fact]
    public async Task WithholdingATrainingAlreadyUnpublished_StagesNoSecondNotice()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var training = TrainingId.Generate();
        var kept = Planned(calendar, training, days: 32, enroll: true);
        await StoreAsync(calendar, kept);

        await DeliverAsync(new TrainingUnpublishedIntegrationEvent(training.Value, Guid.NewGuid()));
        await DeliverAsync(new TrainingWithheldIntegrationEvent(training.Value, Guid.NewGuid(), "Title", "Misleading claims."));

        (await ReadAsync(kept.Id))!.KeptForItsParticipants.Should().BeTrue();
        await using var context = _store.OpenSession();
        (await context.Set<OutboxMessage>().CountAsync(row => row.Name == "TrainingSessionMaintained")).Should().Be(1);
    }

    /// <summary>
    /// A deleted trainer, whose account was erased, has every session canceled, even one with
    /// participants.
    /// </summary>
    [Fact]
    public async Task ADeletedTrainer_HasEverySessionCanceled()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var colleague = TrainerCalendar.OpenFor(TrainerId.Generate());
        var draft = Planned(calendar, TrainingId.Generate(), days: 30, publish: false);
        var attended = Planned(calendar, TrainingId.Generate(), days: 31, enroll: true);
        var colleagues = Planned(colleague, TrainingId.Generate(), days: 31);
        await StoreAsync(calendar, draft, attended);
        await StoreAsync(colleague, colleagues);

        await DeliverAsync(new TrainerDeletedIntegrationEvent(calendar.Id.Value, PhotoId: null));

        (await ReadAsync(draft.Id)).Should().BeNull();
        (await ReadAsync(attended.Id))!.Status.Should().Be(TrainingSessionStatus.Canceled,
            "nobody is left to deliver it");
        (await ReadCalendarAsync(calendar.Id)).Commitments.Should().BeEmpty();
        (await ReadAsync(colleagues.Id))!.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>
    /// A suspended trainer has every published session canceled, even one with participants, and
    /// keeps their drafts and the hours those hold; a colleague's sessions are untouched.
    /// </summary>
    [Fact]
    public async Task ASuspendedTrainer_HasEveryPublishedSessionCanceled_AndKeepsTheirDrafts()
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var colleague = TrainerCalendar.OpenFor(TrainerId.Generate());
        var draft = Planned(calendar, TrainingId.Generate(), days: 30, publish: false);
        var attended = Planned(calendar, TrainingId.Generate(), days: 31, enroll: true);
        var colleagues = Planned(colleague, TrainingId.Generate(), days: 31);
        await StoreAsync(calendar, draft, attended);
        await StoreAsync(colleague, colleagues);

        await DeliverAsync(new TrainerSuspendedIntegrationEvent(calendar.Id.Value, "Repeated breaches."));

        (await ReadAsync(draft.Id))!.Status.Should().Be(TrainingSessionStatus.Draft,
            "a suspension can be undone, and the draft waits for it");
        (await ReadAsync(attended.Id))!.Status.Should().Be(TrainingSessionStatus.Canceled,
            "a suspended trainer delivers nothing");
        (await ReadCalendarAsync(calendar.Id)).Commitments.Should().ContainSingle()
            .Which.TrainingSessionId.Should().Be(draft.Id);
        (await ReadAsync(colleagues.Id))!.Status.Should().Be(TrainingSessionStatus.Published);
    }

    /// <summary>Only the withdrawn colleague's future duty needs a new invitation.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithdrawingASubstitute_ReopensTheSearchAndKeepsTheSession(bool suspended)
    {
        var principal = TrainerCalendar.OpenFor(TrainerId.Generate());
        var colleague = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = Planned(principal, TrainingId.Generate(), days: 30, enroll: true);
        var occurrence = session.Occurrences.Single();
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, colleague, UserId.Generate(), [occurrence.Id], Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(
            session, colleague, session.Replacements.Single().Id, true, true,
            new Dictionary<TrainerId, TrainerCalendar> { [principal.Id] = principal }, Moments.Now, UserId.Generate()).ShouldBeSuccess();
        await StoreAsync(principal, session);
        await StoreAsync(colleague);
        IntegrationEvent fact = suspended
            ? new TrainerSuspendedIntegrationEvent(colleague.Id.Value, "Repeated breaches.")
            : new TrainerDeletedIntegrationEvent(colleague.Id.Value, PhotoId: null);

        await DeliverAsync(fact);
        await DeliverAsync(fact);

        var stored = (await ReadAsync(session.Id))!;
        stored.Status.Should().Be(TrainingSessionStatus.Published);
        var uncovered = stored.Occurrences.Single();
        uncovered.NeedsReplacement.Should().BeTrue();
        uncovered.PostponedAt.Should().BeNull();
        uncovered.ReplacementTrainerId.Should().BeNull();
        (await ReadCalendarAsync(colleague.Id)).Commitments.Should().BeEmpty();
    }

    /// <summary>
    /// NOT-55. A trainer leaves while a colleague still has to teach two of their classes, one of them asked back. The
    /// stored session names that colleague once, with both classes, even after a second delivery.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithdrawingTheTrainer_FreesTheColleagueOnce(bool suspended)
    {
        var (session, principal) = Sessions.PublishedOverTwoDays();
        var colleague = TrainerCalendar.OpenFor(TrainerId.Generate());
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToList();
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, colleague, UserId.Generate(), days.ConvertAll(day => day.Id), Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(
            session, colleague, session.Replacements.Single().Id, true, true,
            new Dictionary<TrainerId, TrainerCalendar> { [principal.Id] = principal }, Moments.Now, UserId.Generate()).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RequestReturn(session, principal, UserId.Generate(), days[1].Id, Moments.Now).ShouldBeSuccess();
        await StoreAsync(principal, session);
        await StoreAsync(colleague);
        (await FreedByAsync(session.Id)).Should().BeEmpty("the session still takes place");
        IntegrationEvent fact = suspended
            ? new TrainerSuspendedIntegrationEvent(principal.Id.Value, "Repeated breaches.")
            : new TrainerDeletedIntegrationEvent(principal.Id.Value, PhotoId: null);

        await DeliverAsync(fact);
        await DeliverAsync(fact);

        (await ReadAsync(session.Id))!.Status.Should().Be(TrainingSessionStatus.Canceled);
        (await FreedByAsync(session.Id)).Should().ContainSingle().Which.Should().BeEquivalentTo(
            new FreedColleagueDto(colleague.Id.Value, days.ConvertAll(day => day.Schedule.StartsAt), WasAskedBack: true),
            options => options.WithStrictOrdering());
        (await FreedByAsync(TrainingSessionId.Generate())).Should().BeEmpty();
    }

    /// <summary>A trainer can have a private calendar without having any sessions at all.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TrainerDeletion_ErasesDeclarationsEvenWithoutSessions(bool hasSession)
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var interval = Unavailability.Create(UnavailabilityId.Generate(), Moments.Now, Moments.Now.AddDays(1))
            .ShouldBeSuccess();
        calendar.DeclareUnavailability(interval, Moments.Now).ShouldBeSuccess();
        await StoreAsync(calendar, hasSession ? [Planned(calendar, TrainingId.Generate(), 30)] : []);
        var deletion = new TrainerDeletedIntegrationEvent(calendar.Id.Value, PhotoId: null);

        await DeliverAsync(deletion);
        await DeliverAsync(deletion);

        (await ReadCalendarAsync(calendar.Id)).Unavailabilities.Should().BeEmpty();
    }

    private static TrainingSession Planned(
        TrainerCalendar calendar,
        TrainingId training,
        int days,
        bool publish = true,
        bool enroll = false)
    {
        var session = TrainingSession.CreateDraft(TrainingSessionId.Generate(), training, calendar.Id, null);
        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days), Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(), Moments.Now).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(Moments.OpenEnrollment(), Moments.Now).ShouldBeSuccess();
        session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()).ShouldBeSuccess();
        session.ChangePrice(Prices.Standard).ShouldBeSuccess();

        if (publish)
        {
            session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
        }

        if (enroll)
        {
            session.ReserveSeat(DeliveryChoice.Onsite, Moments.Now).ShouldBeSuccess();
        }

        return session;
    }

    private async Task StoreAsync(TrainerCalendar calendar, params TrainingSession[] sessions)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        var repository = new TrainingSessionRepository(context);

        foreach (var session in sessions)
        {
            repository.Add(session);
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task DeliverAsync(IntegrationEvent fact, TrainerId? owner = null)
    {
        await using var context = _store.OpenSession();
        var sessions = new TrainingSessionRepository(context);
        var calendars = new TrainerCalendarRepository(context);
        var unitOfWork = new SchedulingUnitOfWork(context);
        var clock = new FixedClock(Moments.Now);

        var delivery = fact switch
        {
            TrainingDeletedIntegrationEvent deleted =>
                new WithdrawSessionsWhenTrainingDeletedIntegrationEventHandler(sessions, calendars, unitOfWork, clock)
                    .HandleAsync(deleted, CancellationToken.None),
            TrainingTransferredIntegrationEvent transferred =>
                new WithdrawSessionsWhenTrainingTransferredIntegrationEventHandler(
                        new OwnerIs(owner), sessions, calendars, unitOfWork, clock)
                    .HandleAsync(transferred, CancellationToken.None),
            TrainingUnpublishedIntegrationEvent unpublished =>
                new WithdrawSessionsWhenTrainingUnpublishedIntegrationEventHandler(
                        sessions, calendars, unitOfWork, clock,
                        new OutboxIntegrationEventPublisher<ISchedulingUnitOfWork>(new OutboxSession(context), clock))
                    .HandleAsync(unpublished, CancellationToken.None),
            TrainingWithheldIntegrationEvent withheld =>
                new WithdrawSessionsWhenTrainingWithheldIntegrationEventHandler(
                        sessions, calendars, unitOfWork, clock,
                        new OutboxIntegrationEventPublisher<ISchedulingUnitOfWork>(new OutboxSession(context), clock))
                    .HandleAsync(withheld, CancellationToken.None),
            TrainerDeletedIntegrationEvent trainerDeleted =>
                new WithdrawSessionsWhenTrainerDeletedIntegrationEventHandler(sessions, calendars, unitOfWork, clock)
                    .HandleAsync(trainerDeleted, CancellationToken.None),
            TrainerSuspendedIntegrationEvent suspended =>
                new WithdrawSessionsWhenTrainerSuspendedIntegrationEventHandler(sessions, calendars, unitOfWork, clock)
                    .HandleAsync(suspended, CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(fact), fact, "Scheduling consumes no such fact."),
        };

        await delivery;
    }

    private async Task<IReadOnlyList<FreedColleagueDto>> FreedByAsync(TrainingSessionId id)
    {
        await using var context = _store.OpenSession();

        return await new FreedColleagueQuery(context).GetByTrainingSessionIdAsync(id.Value);
    }

    private async Task<TrainingSession?> ReadAsync(TrainingSessionId id)
    {
        await using var context = _store.OpenSession();

        return await new TrainingSessionRepository(context).GetByIdAsync(id);
    }

    private async Task<TrainerCalendar> ReadCalendarAsync(TrainerId trainerId)
    {
        await using var context = _store.OpenSession();

        return (await new TrainerCalendarRepository(context).GetByTrainerIdAsync(trainerId))!;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class OwnerIs(TrainerId? owner) : ITrainingOwnerQuery
    {
        public Task<Guid?> GetOwnerIdAsync(Guid trainingId, CancellationToken cancellationToken = default)
            => Task.FromResult(owner?.Value);
    }
}
