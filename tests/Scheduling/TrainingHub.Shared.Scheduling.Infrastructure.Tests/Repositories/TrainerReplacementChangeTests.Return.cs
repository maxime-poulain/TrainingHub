using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>A trainer takes an absence back, or asks a colleague for the class (SES-36, SES-37).</summary>
public partial class TrainerReplacementChangeTests
{
    private readonly UserId _trainerAccount = UserId.Generate();
    private readonly UserId _colleagueAccount = UserId.Generate();
    private readonly TrainerCalendar _colleague = TrainerCalendar.OpenFor(TrainerId.Generate());

    /// <summary>
    /// SES-36. The organizer shown the absence takes it back until the class starts. The colleague still
    /// considering it can no longer accept, and the page offers the action only as long as it is accepted.
    /// </summary>
    /// <param name="administration">Whether the administration asks, rather than the trainer.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TakingAnAbsenceBack_ReturnsTheClassToItsTrainer(bool administration)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, _colleague, _trainerAccount, [days[0].Id], Moments.Now).ShouldBeSuccess();
        session.RequestReplacement([days[1].Id], Moments.Now).ShouldBeSuccess();
        await StoreAsync(store, session, trainer);
        var request = Shown(session, days[0]);

        ActAs(TrainerId.Generate(), UserId.Generate());
        (await RunAsync(store, context => TakeBackAsync(context, request, false))).ShouldContainError(ErrorCodes.NotFound);
        ActAsTheOrganizer(session, administration);
        foreach (var (refused, code) in new[]
        {
            (request with { OccurrenceId = Guid.CreateVersion7() }, ErrorCodes.NotFound),
            (request with { OccurrenceId = Guid.Empty }, TrainingSessionErrorCodes.InvalidReplacement),
            (request with { ExpectedStart = request.ExpectedStart.AddMinutes(1) }, ErrorCodes.ConcurrencyConflict)
        })
        {
            (await RunAsync(store, context => TakeBackAsync(context, refused, administration))).ShouldContainError(code);
        }

        (await SlotAsync(store, days[0], administration)).CanTakeBack.Should().BeTrue();
        (await RunAsync(store, context => TakeBackAsync(context, request, administration))).ShouldBeSuccess();

        var slot = await SlotAsync(store, days[0], administration);
        slot.Should().BeEquivalentTo(new { NeedsReplacement = false, CanTakeBack = false, CandidateId = (Guid?)null });
        (await RunAsync(store, context => TakeBackAsync(context, request, administration))).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        ActAs(_colleague.Id, _colleagueAccount);
        (await RunAsync(store, context => AcceptAsync(context, session.Id.Value, session.Replacements.Single().Id.Value)))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);

        ActAsTheOrganizer(session, administration);
        _clock.Setup(clock => clock.GetUtcNow()).Returns(days[1].Schedule.StartsAt.AddTicks(-1));
        (await SlotAsync(store, days[1], administration)).CanTakeBack.Should().BeTrue();
        _clock.Setup(clock => clock.GetUtcNow()).Returns(days[1].Schedule.StartsAt);
        (await SlotAsync(store, days[1], administration)).CanTakeBack.Should().BeFalse();
        (await RunAsync(store, context => TakeBackAsync(context, Shown(session, days[1]), administration)))
            .ShouldContainError(TrainingSessionErrorCodes.TrainerSettled);
        (await CommitmentsAsync(store, trainer.Id)).Should().BeEquivalentTo(days.Select(day => day.Id));
    }

    /// <summary>
    /// SES-37. Only the session's trainer asks, only the colleague teaching the class answers, and the class
    /// moves with their consent alone.
    /// </summary>
    [Fact]
    public async Task AClassAskedBack_ReturnsWithItsColleaguesConsent()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer, day) = await StoreATaughtClassAsync(store);
        var request = Shown(session, day);

        (await RunAsync(store, context => TakeBackAsync(context, request, true))).ShouldContainError(ErrorCodes.ConcurrencyConflict);
        (await SlotAsync(store, day, administration: true)).CanRequestReturn.Should().BeFalse("only the trainer asks");
        ActAs(_colleague.Id, _colleagueAccount);
        (await SlotAsync(store, day)).CanRequestReturn.Should().BeFalse();
        (await RunAsync(store, context => RequestReturnAsync(context, request))).ShouldContainError(ErrorCodes.NotFound);

        ActAs(trainer.Id, _trainerAccount);
        (await SlotAsync(store, day)).CanRequestReturn.Should().BeTrue();
        (await RunAsync(store, context => RequestReturnAsync(context, request))).ShouldBeSuccess();

        var asked = await SlotAsync(store, day);
        asked.Should().BeEquivalentTo(new
        {
            AskedBack = true,
            CanRequestReturn = false,
            CanPropose = false,
            InvitationId = (Guid?)null,
            CandidateId = _colleague.Id.Value,
            AssignedTrainerId = _colleague.Id.Value
        });
        var id = await RequestIdAsync(store, session);
        (await RunAsync(store, context => AcceptAsync(context, session.Id.Value, id))).ShouldContainError(ErrorCodes.NotFound);
        (await RunAsync(store, context => RequestReturnAsync(context, request))).ShouldContainError(ErrorCodes.ConcurrencyConflict);

        ActAs(_colleague.Id, _colleagueAccount);
        (await SlotAsync(store, day)).Should().BeEquivalentTo(new { AskedBack = true, InvitationId = id });
        (await RunAsync(store, context => AcceptAsync(context, session.Id.Value, id))).ShouldBeSuccess();

        (await CommitmentsAsync(store, _colleague.Id)).Should().BeEmpty();
        (await CommitmentsAsync(store, trainer.Id)).Should().Equal(day.Id);
        ActAs(trainer.Id, _trainerAccount);
        (await SlotAsync(store, day)).Should().BeEquivalentTo(new
        {
            AssignedTrainerId = trainer.Id.Value,
            AskedBack = false,
            CanRequestReturn = false,
            CandidateId = (Guid?)null
        });
    }

    /// <summary>
    /// SES-37. What the trainer agreed to since they asked, or their suspension, keeps the class with the
    /// colleague. The request ends, so the colleague is not asked again for nothing.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ATrainerNoLongerFree_LeavesTheClassWithTheColleague(bool suspended)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer, day) = await StoreATaughtClassAsync(store);
        ActAs(trainer.Id, _trainerAccount);
        (await RunAsync(store, context => RequestReturnAsync(context, Shown(session, day)))).ShouldBeSuccess();
        if (suspended)
        {
            _trainers.Setup(query => query.FindAsync(trainer.Id.Value, It.IsAny<CancellationToken>())).ReturnsAsync((Guid?)null);
        }
        else
        {
            await TakeASeatElsewhereAsync(store);
        }

        ActAs(_colleague.Id, _colleagueAccount);
        var id = await RequestIdAsync(store, session);
        (await RunAsync(store, context => AcceptAsync(context, session.Id.Value, id))).ShouldContainError(ErrorCodes.ConcurrencyConflict);

        (await CommitmentsAsync(store, _colleague.Id)).Should().Equal(day.Id);
        (await CommitmentsAsync(store, trainer.Id)).Should().BeEmpty();
        await using var verify = store.OpenSession();
        (await new TrainingSessionRepository(verify).GetPublishedAsync(session.Id))!.Replacements
            .Single(item => item.Id.Value == id).Outcome.Should().Be("ReturnUnavailable");
    }

    /// <summary>SES-37. A trainer who holds a seat at that time is told at once, and the colleague is not disturbed.</summary>
    [Fact]
    public async Task AskingForAClassDuringAnotherCommitment_IsRefusedAtOnce()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer, day) = await StoreATaughtClassAsync(store);
        await TakeASeatElsewhereAsync(store);
        ActAs(trainer.Id, _trainerAccount);

        (await RunAsync(store, context => RequestReturnAsync(context, Shown(session, day))))
            .ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);

        (await SlotAsync(store, day)).AskedBack.Should().BeFalse();
    }

    /// <summary>
    /// SES-36. A colleague's suspension leaves the class in no calendar, so taking it back checks the
    /// trainer's other commitments. The administration never reads what they are.
    /// </summary>
    [Fact]
    public async Task TakingBackAClassItsColleagueLost_ChecksTheTrainersOtherCommitments()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer, day) = await StoreATaughtClassAsync(store);
        await SuspendTheColleagueAsync(store);
        var enrollment = await TakeASeatElsewhereAsync(store);
        ActAs(trainer.Id, _trainerAccount);
        var request = Shown(session, day);
        (await RunAsync(store, context => TakeBackAsync(context, request, false)))
            .ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
        (await RunAsync(store, context => TakeBackAsync(context, request, true)))
            .ShouldBeFailure().Should().ContainSingle().Which.ErrorCode.Should().Be(ErrorCodes.ConcurrencyConflict);

        await using (var free = store.OpenSession())
        {
            await free.Enrollments.Where(item => item.Id == enrollment).ExecuteDeleteAsync();
        }

        (await RunAsync(store, context => TakeBackAsync(context, request, false))).ShouldBeSuccess();
        (await CommitmentsAsync(store, trainer.Id)).Should().Equal(day.Id);
    }

    /// <summary>
    /// SES-36. The colleague lost the class and the trainer's own account is suspended. The administration
    /// reads that reason, and the class stays in nobody's calendar.
    /// </summary>
    [Fact]
    public async Task TakingBackAClassForASuspendedTrainer_SaysTheirAccountIsNotActive()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer, day) = await StoreATaughtClassAsync(store);
        await SuspendTheColleagueAsync(store);
        _trainers.Setup(query => query.FindAsync(trainer.Id.Value, It.IsAny<CancellationToken>())).ReturnsAsync((Guid?)null);

        var result = await RunAsync(store, context => TakeBackAsync(context, Shown(session, day), true));

        result.ShouldBeFailure().Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            ErrorCode = TrainingSessionErrorCodes.InvalidReplacement,
            ErrorMessage = "The trainer of this session no longer has an active account, so they cannot teach this class."
        });
        (await CommitmentsAsync(store, trainer.Id)).Should().BeEmpty();
    }

    /// <summary>
    /// SES-36. The colleague asked is suspended, so the trainer answers instead or takes the absence back.
    /// The administration may still undo the report, and the page offers it to both.
    /// </summary>
    /// <param name="administration">Whether the administration takes it back, rather than the trainer.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnInvitationLeftToTheTrainer_StillLetsTheAbsenceBeTakenBack(bool administration)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer, day) = await StoreATaughtClassAsync(store);
        ActAs(trainer.Id, _trainerAccount);
        (await RunAsync(store, context => RequestReturnAsync(context, Shown(session, day)))).ShouldBeSuccess();

        await SuspendTheColleagueAsync(store);

        (await SlotAsync(store, day)).InvitationId.Should().Be(await RequestIdAsync(store, session));
        ActAsTheOrganizer(session, administration);
        (await SlotAsync(store, day, administration)).CanTakeBack.Should().BeTrue();
        (await RunAsync(store, context => TakeBackAsync(context, Shown(session, day), administration))).ShouldBeSuccess();
        (await CommitmentsAsync(store, trainer.Id)).Should().Equal(day.Id);
    }

    /// <summary>
    /// SES-35. The colleague refused to give the class back, then was suspended. The class is in nobody's
    /// calendar, so the session cannot become a draft and leave its hours free for another class.
    /// </summary>
    [Fact]
    public async Task AClassLostAfterARefusedReturn_KeepsItsSessionPublished()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer, day) = await StoreATaughtClassAsync(store);
        ActAs(trainer.Id, _trainerAccount);
        (await RunAsync(store, context => RequestReturnAsync(context, Shown(session, day)))).ShouldBeSuccess();
        ActAs(_colleague.Id, _colleagueAccount);
        var id = await RequestIdAsync(store, session);
        (await RunAsync(store, context => Change(context).AnswerAsync(session.Id.Value, id, false, CancellationToken.None))).ShouldBeSuccess();
        await SuspendTheColleagueAsync(store);

        (await UnpublishAsync()).ShouldContainError(TrainingSessionErrorCodes.InvalidReplacement);

        ActAs(trainer.Id, _trainerAccount);
        (await RunAsync(store, context => TakeBackAsync(context, Shown(session, day), false))).ShouldBeSuccess();
        (await UnpublishAsync()).ShouldBeSuccess();
        (await CommitmentsAsync(store, trainer.Id)).Should().Equal(day.Id);

        // Both stacks return a session to draft through this shared change.
        Task<Result> UnpublishAsync() => RunAsync(store, async context => (await OwnTrainingSessionChange.ActAsync(
            new TrainingSessionRepository(context), new SchedulingUnitOfWork(context), trainer.Id, session.Id.Value,
            stored => Task.FromResult(stored.Unpublish(Moments.Now)))).Match(_ => Result.Success(), Result.Failure));
    }

    /// <summary>SES-37. A class asked back awaits an answer, so its session comes first, even before one without a date.</summary>
    [Fact]
    public async Task AClassAskedBack_BringsItsSessionToTheTopOfThePage()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer, day) = await StoreATaughtClassAsync(store);
        var (postponed, calendar) = Sessions.Published();
        TrainingSessionPlanningDomainService.PostponeWithoutDate(postponed, calendar, postponed.OnlyOccurrenceId(), Moments.Now)
            .ShouldBeSuccess();
        await using var context = store.OpenSession();
        context.TrainingSessions.Add(postponed);
        context.TrainerCalendars.Add(calendar);
        await context.SaveChangesAsync();
        ActAs(trainer.Id, _trainerAccount);
        (await ReadAsync(context, administration: true)).Items.Select(item => item.TrainingSessionId)
            .Should().Equal(postponed.Id.Value, session.Id.Value);

        (await RunAsync(store, other => RequestReturnAsync(other, Shown(session, day)))).ShouldBeSuccess();

        (await ReadAsync(context, administration: true)).Items.Select(item => item.TrainingSessionId)
            .Should().Equal(session.Id.Value, postponed.Id.Value);
    }

    /// <summary>SES-37. Silence is settled when the class starts, although no class awaits cover.</summary>
    [Fact]
    public async Task AnUnansweredReturn_IsSettledAtTheStart()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer, day) = await StoreATaughtClassAsync(store);
        ActAs(trainer.Id, _trainerAccount);
        (await RunAsync(store, context => RequestReturnAsync(context, Shown(session, day)))).ShouldBeSuccess();

        await using var worker = store.OpenSession();
        var sessions = new TrainingSessionRepository(worker);
        (await sessions.GetWithDueReplacementsAsync(day.Schedule.StartsAt.AddTicks(-1), 10)).Should().BeEmpty();
        (await sessions.GetReplacementDutiesAsync(trainer.Id, day.Schedule.StartsAt)).Should().ContainSingle();
        var due = (await sessions.GetWithDueReplacementsAsync(day.Schedule.StartsAt, 10)).Should().ContainSingle().Which;
        due.ExpireReplacements(day.Schedule.StartsAt).ShouldBeSuccess();
        await worker.SaveChangesAsync();

        (await sessions.GetWithDueReplacementsAsync(day.Schedule.StartsAt, 10)).Should().BeEmpty();
        due.Occurrences.Single().Should().BeEquivalentTo(new { ReplacementTrainerId = _colleague.Id, NeedsReplacement = false, AwaitsNewDate = false });
    }

    /// <summary>
    /// SES-37. The version before ADR 0212 stored an invitation of the trainer to their colleague's class.
    /// It is offered to nobody, cannot take the class, and ends without postponing it.
    /// </summary>
    /// <param name="askedAgain">Whether the trainer asks their colleague before the class starts.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASelfInvitationStoredEarlier_NeitherMovesNorPostponesTheClass(bool askedAgain)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer, day) = await StoreATaughtClassAsync(store);
        ActAs(trainer.Id, _trainerAccount);
        (await RunAsync(store, context => RequestReturnAsync(context, Shown(session, day)))).ShouldBeSuccess();
        var stored = await RequestIdAsync(store, session);
        await using (var earlier = store.OpenSession())
        {
            await earlier.Set<TrainerReplacement>().Where(item => item.Id == TrainerReplacementId.Create(stored))
                .ExecuteUpdateAsync(row => row.SetProperty(item => item.Outcome, TrainerReplacement.Pending));
            await earlier.Set<TrainingOccurrence>().ExecuteUpdateAsync(row => row.SetProperty(item => item.NeedsReplacement, true));
        }

        (await SlotAsync(store, day)).Should().BeEquivalentTo(new
        {
            InvitationId = (Guid?)null,
            CandidateId = (Guid?)null,
            CanRequestReturn = true,
            CanTakeBack = false
        });
        (await RunAsync(store, context => AcceptAsync(context, session.Id.Value, stored))).ShouldContainError(ErrorCodes.NotFound);
        if (askedAgain)
        {
            (await RunAsync(store, context => RequestReturnAsync(context, Shown(session, day)))).ShouldBeSuccess();
        }

        await using var worker = store.OpenSession();
        var due = (await new TrainingSessionRepository(worker).GetWithDueReplacementsAsync(day.Schedule.StartsAt, 10)).Single();
        due.ExpireReplacements(day.Schedule.StartsAt).ShouldBeSuccess();

        due.Replacements.Single(item => item.Id.Value == stored).Outcome.Should().Be("Expired");
        due.Occurrences.Single().Should().BeEquivalentTo(new { ReplacementTrainerId = _colleague.Id, NeedsReplacement = false, AwaitsNewDate = false });
        (await CommitmentsAsync(store, _colleague.Id)).Should().Equal(day.Id);
    }

    private async Task SuspendTheColleagueAsync(SchedulingStore store)
    {
        await using var context = store.OpenSession();
        var colleague = (await new TrainerCalendarRepository(context).GetByTrainerIdAsync(_colleague.Id))!;
        var duty = (await new TrainingSessionRepository(context).GetReplacementDutiesAsync(_colleague.Id, Moments.Now)).Single();
        TrainingSessionPlanningDomainService.WithdrawSubstitute(duty, colleague, Moments.Now).ShouldBeSuccess();
        await context.SaveChangesAsync();
    }

    private static OwnClassRequest Shown(TrainingSession session, TrainingOccurrence day)
        => new(session.Id.Value, day.Id.Value, day.Schedule.StartsAt);

    private static async Task<Result> RunAsync(SchedulingStore store, Func<SchedulingDbContext, Task<Result>> run)
    {
        await using var context = store.OpenSession();
        return await run(context);
    }

    private static async Task<IEnumerable<TrainingOccurrenceId>> CommitmentsAsync(SchedulingStore store, TrainerId trainer)
    {
        await using var context = store.OpenSession();
        var calendar = await new TrainerCalendarRepository(context).GetByTrainerIdAsync(trainer);
        return [.. calendar!.Commitments.Select(item => item.TrainingOccurrenceId)];
    }

    private static async Task<Guid> RequestIdAsync(SchedulingStore store, TrainingSession session)
    {
        await using var context = store.OpenSession();
        return (await new TrainingSessionRepository(context).GetPublishedAsync(session.Id))!.Replacements
            .Single(item => item.CandidateId == session.TrainerId && item.AnsweredAt is null).Id.Value;
    }

    private async Task<(TrainingSession Session, TrainerCalendar Trainer, TrainingOccurrence Day)> StoreATaughtClassAsync(SchedulingStore store)
    {
        var (session, trainer) = Sessions.Published();
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, _colleague, _trainerAccount, [session.OnlyOccurrenceId()], Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _colleague, session.Replacements.Single().Id, true, true,
            new Dictionary<TrainerId, TrainerCalendar> { [trainer.Id] = trainer }, Moments.Now, _colleagueAccount).ShouldBeSuccess();
        await StoreAsync(store, session, trainer);
        return (session, trainer, session.Occurrences.Single());
    }

    private async Task StoreAsync(SchedulingStore store, TrainingSession session, TrainerCalendar trainer)
    {
        _clock.Setup(clock => clock.GetUtcNow()).Returns(Moments.Now);
        _trainers.Setup(query => query.FindAsync(trainer.Id.Value, It.IsAny<CancellationToken>())).ReturnsAsync(_trainerAccount.Value);
        _titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string>());
        await using var seed = store.OpenSession();
        seed.TrainingSessions.Add(session);
        seed.TrainerCalendars.AddRange(trainer, _colleague);
        await seed.SaveChangesAsync();
    }

    private async Task<EnrollmentId> TakeASeatElsewhereAsync(SchedulingStore store)
    {
        var (other, calendar) = Sessions.Published();
        var enrollment = PublishedSessions.Enroll(other, _trainerAccount);
        await using var context = store.OpenSession();
        context.TrainingSessions.Add(other);
        context.TrainerCalendars.Add(calendar);
        context.Enrollments.Add(enrollment);
        await context.SaveChangesAsync();
        return enrollment.Id;
    }

    private async Task<ReplacementSlotDto> SlotAsync(SchedulingStore store, TrainingOccurrence day, bool administration = false)
    {
        await using var context = store.OpenSession();
        return (await ReadAsync(context, administration)).Items.SelectMany(item => item.Slots)
            .Single(item => item.OccurrenceId == day.Id.Value);
    }

    private void ActAsTheOrganizer(TrainingSession session, bool administration)
        => ActAs(administration ? TrainerId.Generate() : session.TrainerId, administration ? UserId.Generate() : _trainerAccount);

    private void ActAs(TrainerId trainer, UserId account)
    {
        _user.SetupGet(user => user.TrainerId).Returns(trainer.Value);
        _user.SetupGet(user => user.UserId).Returns(account.Value);
    }

    /// <summary>Take an absence back through the shared change or a host's use case.</summary>
    protected virtual Task<Result> TakeBackAsync(SchedulingDbContext context, OwnClassRequest request, bool administration)
        => Change(context).TakeBackAbsenceAsync(request, administration, CancellationToken.None);

    /// <summary>Ask for a class back through the shared change or a host's use case.</summary>
    protected virtual Task<Result> RequestReturnAsync(SchedulingDbContext context, OwnClassRequest request)
        => Change(context).RequestReturnAsync(request, CancellationToken.None);
}
