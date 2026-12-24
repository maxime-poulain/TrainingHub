using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence;

/// <summary>
/// SES-36, SES-37, SES-38. Who teaches a class, disputed on SQL Server: two decisions made on the same reading
/// never both commit, so the class always has one trainer and one calendar (ADR 0212, ADR 0214).
/// </summary>
public sealed class ClassReturnPersistenceTests(SchedulingDatabase database) : IClassFixture<SchedulingDatabase>
{
    private readonly TrainerCalendar _colleague = TrainerCalendar.OpenFor(TrainerId.Generate());

    /// <summary>The trainer takes the absence back while the colleague accepts to cover it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TakingBack_AndAccepting_OnlyOneDecides(bool trainerFirst)
    {
        var (session, trainer) = Sessions.Published();
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, _colleague, UserId.Generate(), [session.OnlyOccurrenceId()], Moments.Now).ShouldBeSuccess();
        await StoreAsync(session, trainer);

        await RaceAsync(session, trainerFirst,
            (stored, own, _) => TrainingSessionPlanningDomainService.TakeBackAbsence(
                stored, own, stored.OnlyOccurrenceId(), Moments.Now).ShouldBeSuccess(),
            (stored, own, colleague) => TrainingSessionPlanningDomainService.AnswerReplacement(stored, colleague,
                stored.Replacements.Single().Id, true, true, new Dictionary<TrainerId, TrainerCalendar> { [own.Id] = own },
                Moments.Now, UserId.Generate()).ShouldBeSuccess());

        await ShouldBeTaughtByAsync(session, trainerFirst ? trainer.Id : _colleague.Id);
    }

    /// <summary>The colleague gives the class back in the last instant, while the worker closes the request at the start.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GivingBack_AndTheStart_OnlyOneDecides(bool consentFirst)
    {
        var session = await StoreAClassAskedBackAsync();
        var start = session.Occurrences.Single().Schedule.StartsAt;

        await RaceAsync(session, consentFirst,
            (stored, own, colleague) => GiveBack(stored, own, colleague, start.AddTicks(-1)),
            (stored, _, _) => stored.ExpireReplacements(start).ShouldBeSuccess());

        await ShouldBeTaughtByAsync(session, consentFirst ? session.TrainerId : _colleague.Id);
    }

    /// <summary>
    /// The colleague gives the class up while somebody else decides about it. Whoever commits first decides, and
    /// the class is in the calendar of whoever holds it, or in none.
    /// </summary>
    /// <param name="rival">What the other request does.</param>
    /// <param name="givenUpFirst">Whether the colleague commits first.</param>
    [Theory]
    [InlineData("Postpone", true)]
    [InlineData("Postpone", false)]
    [InlineData("Suspend", true)]
    [InlineData("Suspend", false)]
    [InlineData("GiveBack", true)]
    [InlineData("GiveBack", false)]
    [InlineData("Start", true)]
    [InlineData("Start", false)]
    public async Task GivingUp_AndAnotherDecision_OnlyOneDecides(string rival, bool givenUpFirst)
    {
        var session = await StoreAClassAskedBackAsync();
        var day = session.Occurrences.Single();

        await RaceAsync(session, givenUpFirst,
            (stored, _, colleague) => TrainingSessionPlanningDomainService.GiveUpClass(
                stored, colleague, day.Id, Moments.Now).ShouldBeSuccess(),
            Decide);

        await using var scope = database.OpenScope();
        var (kept, trainer, holder) = await ReadAsync(scope, session);
        var expected = givenUpFirst ? "GivenUp" : rival;
        kept.Occurrences.Single().Should().BeEquivalentTo(new
        {
            ReplacementTrainerId = expected == "Start" ? _colleague.Id : null,
            NeedsReplacement = expected is "GivenUp" or "Postpone" or "Suspend",
            AwaitsNewDate = expected == "Postpone"
        });
        holder.Commitments.Should().HaveCount(expected == "Start" ? 1 : 0);
        trainer.Commitments.Should().HaveCount(expected == "GiveBack" ? 1 : 0);

        void Decide(TrainingSession stored, TrainerCalendar own, TrainerCalendar colleague)
        {
            if (rival == "GiveBack")
            {
                GiveBack(stored, own, colleague, Moments.Now);
                return;
            }

            (rival switch
            {
                "Postpone" => TrainingSessionPlanningDomainService.PostponeWithoutDate(stored, colleague, day.Id, Moments.Now),
                "Suspend" => TrainingSessionPlanningDomainService.WithdrawSubstitute(stored, colleague, Moments.Now),
                _ => stored.ExpireReplacements(day.Schedule.StartsAt)
            }).ShouldBeSuccess();
        }
    }

    /// <summary>The first pass of the worker finds, on SQL Server, a held class an earlier version left awaiting cover, and repairs it once.</summary>
    [Fact]
    public async Task AHeldClassStoredAwaitingCover_IsRepairedByTheFirstPass()
    {
        var session = await StoreAClassAskedBackAsync();
        await using (var earlier = database.OpenScope())
        {
            await Get<SchedulingDbContext>(earlier).Set<TrainingOccurrence>().Where(day => day.Id == session.Occurrences.Single().Id)
                .ExecuteUpdateAsync(row => row.SetProperty(day => day.NeedsReplacement, true));
        }

        await using (var worker = database.OpenScope())
        {
            var sessions = Get<ITrainingSessionRepository>(worker);
            var due = (await sessions.GetWithDueReplacementsAsync(Moments.Now, 100)).Single(item => item.Id == session.Id);
            due.ExpireReplacements(Moments.Now).ShouldBeSuccess();
            sessions.Update(due);
            await Get<ISchedulingUnitOfWork>(worker).SaveChangesAsync();
        }

        await using var again = database.OpenScope();
        (await Get<ITrainingSessionRepository>(again).GetWithDueReplacementsAsync(Moments.Now, 100))
            .Should().NotContain(item => item.Id == session.Id);
        await ShouldBeTaughtByAsync(session, _colleague.Id);
    }

    /// <summary>The colleague gives the class back while its trainer plans something else at that time.</summary>
    [Fact]
    public async Task GivingBack_AndAnotherReservation_NeverHoldTheSameTime()
    {
        var session = await StoreAClassAskedBackAsync();
        await using (var consent = database.OpenScope())
        {
            var (stored, own, colleague) = await ReadAsync(consent, session);
            await using (var planning = database.OpenScope())
            {
                var calendar = (await Get<ITrainerCalendarRepository>(planning).GetByTrainerIdAsync(session.TrainerId))!;
                var draft = Sessions.DraftFor(calendar).Session;
                TrainingSessionPlanningDomainService.PlanOccurrence(draft, calendar, TrainingOccurrenceId.Generate(),
                    session.Occurrences.Single().Schedule, Moments.Now).ShouldBeSuccess();
                Get<ITrainingSessionRepository>(planning).Add(draft);
                Get<ITrainerCalendarRepository>(planning).Update(calendar);
                await Get<ISchedulingUnitOfWork>(planning).SaveChangesAsync();
            }

            GiveBack(stored, own, colleague, Moments.Now);
            Stage(consent, stored, own, colleague);
            var late = () => Get<ISchedulingUnitOfWork>(consent).SaveChangesAsync();
            await late.Should().ThrowAsync<ConcurrencyConflictException>();
        }

        await using var again = database.OpenScope();
        var (kept, busy, holder) = await ReadAsync(again, session);
        kept.Occurrences.Single().ReplacementTrainerId.Should().Be(_colleague.Id);
        busy.Commitments.Should().ContainSingle().Which.TrainingSessionId.Should().NotBe(session.Id);
        holder.Commitments.Should().ContainSingle();
    }

    /// <summary>
    /// The trainer enrolls elsewhere at those hours while the class is about to return to them, given back by
    /// the colleague or taken back once the colleague lost it. The return waits for the account and reads the seat.
    /// </summary>
    /// <param name="lost">Whether the colleague lost the class, rather than gives it back.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEnrollmentOfTheTrainer_RefusesTheClassThatWaitedForIt(bool lost)
    {
        var account = UserId.Generate();
        var session = await StoreAClassAskedBackAsync();
        var (attended, calendar) = Sessions.Published();
        await using (var setup = database.OpenScope())
        {
            Get<ITrainingSessionRepository>(setup).Add(attended);
            Get<ITrainerCalendarRepository>(setup).Add(calendar);
            if (lost)
            {
                var (stored, _, colleague) = await ReadAsync(setup, session);
                TrainingSessionPlanningDomainService.WithdrawSubstitute(stored, colleague, Moments.Now).ShouldBeSuccess();
                Stage(setup, stored, colleague);
            }

            await Get<ISchedulingUnitOfWork>(setup).SaveChangesAsync();
        }

        await using var enrolling = database.OpenScope();
        await using var returning = database.OpenScope();
        var sessions = Get<ITrainingSessionRepository>(enrolling);
        var offered = (await sessions.GetPublishedAsync(attended.Id))!;
        var enrollment = (await EnrollmentDomainService.EnrollAsync(offered, EnrollmentId.Generate(), account, null, DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), Moments.Now)).ShouldBeSuccess();
        await using var held = await sessions.LockCommitmentsAsync(account);

        var people = new People(account, lost ? session.TrainerId : _colleague.Id);
        var change = new TrainerReplacementChange(Get<ITrainingSessionRepository>(returning), Get<ITrainerCalendarRepository>(returning),
            Get<IEnrollmentRepository>(returning), people, people, people, Get<ISchedulingUnitOfWork>(returning), new StoppedClock());
        var day = session.Occurrences.Single();
        var answer = lost
            ? change.TakeBackAbsenceAsync(new OwnClassRequest(session.Id.Value, day.Id.Value, day.Schedule.StartsAt), false, CancellationToken.None)
            : change.AnswerAsync(session.Id.Value, session.Replacements.Last().Id.Value, true, CancellationToken.None);
        await Task.Delay(TimeSpan.FromSeconds(1));
        answer.IsCompleted.Should().BeFalse("the trainer's account is locked by their enrollment");
        sessions.Update(offered);
        Get<IEnrollmentRepository>(enrolling).Add(enrollment);
        await Get<ISchedulingUnitOfWork>(enrolling).SaveChangesAsync();
        await held.CommitAsync(CancellationToken.None);

        (await answer).ShouldContainError(lost ? TrainingSessionErrorCodes.CommitmentConflict : ErrorCodes.ConcurrencyConflict);
        await using var again = database.OpenScope();
        var (kept, own, holder) = await ReadAsync(again, session);
        own.Commitments.Should().BeEmpty();
        holder.Commitments.Should().HaveCount(lost ? 0 : 1);
        kept.Occurrences.Single().NeedsReplacement.Should().Be(lost);
    }

    // Both read the class before either commits.
    private async Task RaceAsync(TrainingSession session, bool firstWins,
        Action<TrainingSession, TrainerCalendar, TrainerCalendar> first, Action<TrainingSession, TrainerCalendar, TrainerCalendar> second)
    {
        await using var firstScope = database.OpenScope();
        await using var secondScope = database.OpenScope();
        foreach (var (scope, decide) in new[] { (firstScope, first), (secondScope, second) })
        {
            var (stored, own, colleague) = await ReadAsync(scope, session);
            decide(stored, own, colleague);
            Stage(scope, stored, own, colleague);
        }

        var (winner, loser) = firstWins ? (firstScope, secondScope) : (secondScope, firstScope);
        await Get<ISchedulingUnitOfWork>(winner).SaveChangesAsync();
        var late = () => Get<ISchedulingUnitOfWork>(loser).SaveChangesAsync();
        await late.Should().ThrowAsync<ConcurrencyConflictException>();
    }

    private async Task ShouldBeTaughtByAsync(TrainingSession session, TrainerId expected)
    {
        await using var scope = database.OpenScope();
        var (stored, own, colleague) = await ReadAsync(scope, session);
        var day = stored.Occurrences.Single();
        (day.ReplacementTrainerId ?? stored.TrainerId).Should().Be(expected);
        day.NeedsReplacement.Should().BeFalse();
        own.Commitments.Should().HaveCount(expected == own.Id ? 1 : 0);
        colleague.Commitments.Should().HaveCount(expected == colleague.Id ? 1 : 0);
    }

    private async Task<TrainingSession> StoreAClassAskedBackAsync()
    {
        var (session, trainer) = Sessions.Published();
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, _colleague, UserId.Generate(), [session.OnlyOccurrenceId()], Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _colleague, session.Replacements.Single().Id, true, true,
            new Dictionary<TrainerId, TrainerCalendar> { [trainer.Id] = trainer }, Moments.Now, UserId.Generate()).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RequestReturn(
            session, trainer, UserId.Generate(), session.OnlyOccurrenceId(), Moments.Now).ShouldBeSuccess();
        await StoreAsync(session, trainer);

        return session;
    }

    private async Task StoreAsync(TrainingSession session, TrainerCalendar trainer)
    {
        await using var scope = database.OpenScope();
        Get<ITrainingSessionRepository>(scope).Add(session);
        Get<ITrainerCalendarRepository>(scope).Add(trainer);
        Get<ITrainerCalendarRepository>(scope).Add(_colleague);
        await Get<ISchedulingUnitOfWork>(scope).SaveChangesAsync();
    }

    private async Task<(TrainingSession Session, TrainerCalendar Trainer, TrainerCalendar Colleague)> ReadAsync(
        AsyncServiceScope scope, TrainingSession session)
    {
        var calendars = Get<ITrainerCalendarRepository>(scope);
        return ((await Get<ITrainingSessionRepository>(scope).GetByIdAsync(session.Id))!,
            (await calendars.GetByTrainerIdAsync(session.TrainerId))!, (await calendars.GetByTrainerIdAsync(_colleague.Id))!);
    }

    private static void GiveBack(TrainingSession session, TrainerCalendar trainer, TrainerCalendar colleague, DateTimeOffset now)
        => TrainingSessionPlanningDomainService.AnswerReturn(
            session, colleague, trainer, session.Replacements.Single(item => item.AnsweredAt is null).Id, true, true, now).ShouldBeSuccess();

    private static void Stage(AsyncServiceScope scope, TrainingSession session, params TrainerCalendar[] calendars)
    {
        Get<ITrainingSessionRepository>(scope).Update(session);
        foreach (var calendar in calendars)
        {
            Get<ITrainerCalendarRepository>(scope).Update(calendar);
        }
    }

    private static T Get<T>(AsyncServiceScope scope) where T : notnull => scope.ServiceProvider.GetRequiredService<T>();

    private sealed class StoppedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Moments.Now;
    }

    // The account belongs to the session's trainer. The caller is that trainer or the colleague.
    private sealed class People(UserId account, TrainerId caller)
        : IActiveTrainerAccountQuery, IAccountVerificationQuery, ICurrentUserService
    {
        public Guid UserId { get; } = Guid.CreateVersion7();
        public bool CanActForCenter => false;
        public bool IsTrainer => true;
        public Guid TrainerId => caller.Value;

        public Task<Guid?> FindAsync(Guid trainerId, CancellationToken cancellationToken) => Task.FromResult<Guid?>(account.Value);

        public Task<bool> IsVerifiedAsync(Guid userId, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
