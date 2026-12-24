using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.DomainEvents;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>A colleague keeps the class they agreed to teach, and alone gives it up (SES-38).</summary>
public partial class TrainerReplacementChangeTests
{
    private readonly TrainerId _other = TrainerId.Generate();

    /// <summary>
    /// SES-38. The page says that a colleague holds the class and offers no search. Neither the trainer nor the
    /// administration invites anybody or reports the absence again, and nothing is stored.
    /// </summary>
    /// <param name="administration">Whether the administration asks, rather than the trainer.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AClassAColleagueHolds_IsAskedOfNobodyElse(bool administration)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, _, day) = await StoreATaughtClassAsync(store);
        KnowTheOtherColleague();
        ActAsTheOrganizer(session, administration);
        (await SlotAsync(store, day, administration)).Should().BeEquivalentTo(
            new { HeldByAColleague = true, CanPropose = false, CanTakeBack = false, CanGiveUp = false });

        foreach (var candidate in new[] { _other.Value, (Guid?)null })
        {
            var request = new ReplacementProposalRequest(session.Id.Value, candidate, [day.Id.Value], null, null, null, true);
            (await RunAsync(store, context => ProposeAsync(context, request, administration)))
                .ShouldBeFailure().Should().ContainSingle().Which.ErrorCode.Should().Be(TrainingSessionErrorCodes.HeldByAColleague);
        }

        (await FindAsync(store, session)).Replacements.Should().ContainSingle();
        (await SlotAsync(store, day, administration)).NeedsReplacement.Should().BeFalse();
        ActAs(_colleague.Id, _colleagueAccount);
        (await SlotAsync(store, day)).Should().BeEquivalentTo(
            new { HeldByAColleague = false, CanGiveUp = true }, "the colleague reads their own class, and organizes nothing");
    }

    /// <summary>
    /// SES-38. Only the colleague who agreed gives the class up, at the time they were shown and until it starts.
    /// Anybody else reads that there is no such class. It then awaits cover and leaves their page.
    /// </summary>
    [Fact]
    public async Task AClassGivenUp_AwaitsCoverAgain()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer, day) = await StoreATaughtClassAsync(store);
        KnowTheOtherColleague();
        var request = Shown(session, day);
        foreach (var stranger in new[] { trainer.Id, _other, TrainerId.Generate() })
        {
            ActAs(stranger, UserId.Generate());
            (await RunAsync(store, context => GiveUpAsync(context, request))).ShouldContainError(ErrorCodes.NotFound);
        }

        ActAs(_colleague.Id, _colleagueAccount);
        foreach (var (refused, code) in new[]
        {
            (request with { TrainingSessionId = Guid.Empty }, TrainingSessionErrorCodes.InvalidReplacement),
            (request with { OccurrenceId = Guid.Empty }, TrainingSessionErrorCodes.InvalidReplacement),
            (request with { ExpectedStart = default }, TrainingSessionErrorCodes.InvalidReplacement),
            (request with { TrainingSessionId = Guid.CreateVersion7() }, ErrorCodes.NotFound),
            (request with { OccurrenceId = Guid.CreateVersion7() }, ErrorCodes.NotFound),
            (request with { ExpectedStart = request.ExpectedStart.AddMinutes(1) }, ErrorCodes.ConcurrencyConflict)
        })
        {
            (await RunAsync(store, context => GiveUpAsync(context, refused))).ShouldContainError(code);
        }

        _clock.Setup(clock => clock.GetUtcNow()).Returns(day.Schedule.StartsAt);
        (await SlotAsync(store, day)).CanGiveUp.Should().BeFalse();
        (await RunAsync(store, context => GiveUpAsync(context, request))).ShouldContainError(TrainingSessionErrorCodes.TrainerSettled);
        (await CommitmentsAsync(store, _colleague.Id)).Should().Equal(day.Id);
        _clock.Setup(clock => clock.GetUtcNow()).Returns(day.Schedule.StartsAt.AddTicks(-1));
        (await SlotAsync(store, day)).CanGiveUp.Should().BeTrue();

        (await RunAsync(store, context => GiveUpAsync(context, request))).ShouldBeSuccess();

        (await CommitmentsAsync(store, _colleague.Id)).Should().BeEmpty();
        (await CommitmentsAsync(store, trainer.Id)).Should().BeEmpty();
        await using (var context = store.OpenSession())
        {
            (await ReadAsync(context, administration: false)).Items.Should().BeEmpty("the class is no longer theirs");
        }

        (await RunAsync(store, context => GiveUpAsync(context, request))).ShouldContainError(ErrorCodes.NotFound);
        ActAs(trainer.Id, _trainerAccount);
        (await SlotAsync(store, day)).Should().BeEquivalentTo(new
        {
            NeedsReplacement = true,
            HeldByAColleague = false,
            CanPropose = true,
            CanTakeBack = true,
            CanGiveUp = false,
            AssignedTrainerId = trainer.Id.Value
        });
        (await RunAsync(store, context => ProposeAsync(context,
            new ReplacementProposalRequest(session.Id.Value, _other.Value, [day.Id.Value], null, null, null, true), false))).ShouldBeSuccess();
    }

    /// <summary>
    /// SES-38. The trainer had asked for the class back. The colleague gives it up instead: the question leaves
    /// both pages, and the trainer may take the absence back.
    /// </summary>
    [Fact]
    public async Task AClassGivenUpWhileItIsAskedBack_EndsTheQuestion()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer, day) = await StoreATaughtClassAsync(store);
        ActAs(trainer.Id, _trainerAccount);
        (await RunAsync(store, context => RequestReturnAsync(context, Shown(session, day)))).ShouldBeSuccess();
        var question = await RequestIdAsync(store, session);
        ActAs(_colleague.Id, _colleagueAccount);
        (await SlotAsync(store, day)).Should().BeEquivalentTo(new { AskedBack = true, CanGiveUp = true });

        (await RunAsync(store, context => GiveUpAsync(context, Shown(session, day)))).ShouldBeSuccess();

        (await RunAsync(store, context => AcceptAsync(context, session.Id.Value, question))).ShouldContainError(ErrorCodes.NotFound);
        ActAs(trainer.Id, _trainerAccount);
        (await SlotAsync(store, day)).Should().BeEquivalentTo(new { AskedBack = false, InvitationId = (Guid?)null, CanTakeBack = true });
        (await RunAsync(store, context => TakeBackAsync(context, Shown(session, day), false))).ShouldBeSuccess();
        (await CommitmentsAsync(store, trainer.Id)).Should().Equal(day.Id);
    }

    /// <summary>
    /// SES-38. The worker repairs what an earlier version stored, and leaves alone a class its colleague gave up:
    /// that one awaits cover until its start, then is postponed.
    /// </summary>
    [Fact]
    public async Task AClassGivenUp_IsLeftToItsTrainerUntilItsStart()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, _, day) = await StoreATaughtClassAsync(store);
        ActAs(_colleague.Id, _colleagueAccount);
        (await RunAsync(store, context => GiveUpAsync(context, Shown(session, day)))).ShouldBeSuccess();

        await using var worker = store.OpenSession();
        var sessions = new TrainingSessionRepository(worker);
        (await sessions.GetWithDueReplacementsAsync(day.Schedule.StartsAt.AddTicks(-1), 10)).Should().BeEmpty();

        var due = (await sessions.GetWithDueReplacementsAsync(day.Schedule.StartsAt, 10)).Should().ContainSingle().Which;
        due.ExpireReplacements(day.Schedule.StartsAt.AddTicks(-1)).ShouldBeSuccess();
        due.Occurrences.Single().Should().BeEquivalentTo(new { NeedsReplacement = true, AwaitsNewDate = false });
        due.ExpireReplacements(day.Schedule.StartsAt).ShouldBeSuccess();
        due.Occurrences.Single().AwaitsNewDate.Should().BeTrue();
    }

    /// <summary>
    /// SES-38. An earlier version let the trainer ask another colleague for a class one already held, or report
    /// its absence again. The first pass of the worker ends that, long before the start, and the class goes on.
    /// </summary>
    /// <param name="stored">What the earlier version left behind.</param>
    [Theory]
    [InlineData("AnotherColleagueWasAsked")]
    [InlineData("AnotherColleagueDeclined")]
    [InlineData("TheAbsenceWasReportedAgain")]
    public async Task AHeldClassStoredAwaitingCover_StaysWithItsColleague(string stored)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, _, day) = await StoreATaughtClassAsync(store);
        KnowTheOtherColleague();
        var invitation = stored == "TheAbsenceWasReportedAgain" ? null : await StoreAnInvitationOfTheOtherColleagueAsync(store, session, [day]);
        if (stored == "AnotherColleagueDeclined")
        {
            await using var answered = store.OpenSession();
            await answered.Set<TrainerReplacement>().Where(item => item.Id == invitation).ExecuteUpdateAsync(row => row
                .SetProperty(item => item.Outcome, "Declined").SetProperty(item => item.AnsweredAt, Moments.Now));
        }

        await ReportAgainAsync(store, day);
        await TheInvitationOffersNothingAsync(store, session, invitation, stored == "AnotherColleagueWasAsked");

        await using (var worker = store.OpenSession())
        {
            var sessions = new TrainingSessionRepository(worker);
            var due = (await sessions.GetWithDueReplacementsAsync(Moments.Now, 10)).Should().ContainSingle().Which;
            due.ExpireReplacements(Moments.Now).ShouldBeSuccess();
            due.DomainEvents.OfType<TrainerReplacementChangedDomainEvent>().Select(fact => (fact.Outcome.Name, fact.CandidateId))
                .Should().Equal(stored == "AnotherColleagueWasAsked" ? [("Withdrawn", _other)] : []);
            sessions.Update(due);
            await worker.SaveChangesAsync();
            (await sessions.GetWithDueReplacementsAsync(Moments.Now, 10)).Should().BeEmpty("the repair is made once");
        }

        var kept = await FindAsync(store, session);
        kept.ExpireReplacements(day.Schedule.StartsAt).ShouldBeSuccess();
        kept.Occurrences.Single().Should().BeEquivalentTo(
            new { ReplacementTrainerId = _colleague.Id, NeedsReplacement = false, AwaitsNewDate = false });
        (await CommitmentsAsync(store, _colleague.Id)).Should().Equal(day.Id);
    }

    /// <summary>SES-38. The worker first runs when the class already started: the class is still taught, not postponed.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AHeldClassStoredAwaitingCover_IsNotPostponedByALateWorker(bool invited)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, _, day) = await StoreATaughtClassAsync(store);
        if (invited)
        {
            await StoreAnInvitationOfTheOtherColleagueAsync(store, session, [day]);
        }

        await ReportAgainAsync(store, day);

        await using var worker = store.OpenSession();
        var due = (await new TrainingSessionRepository(worker).GetWithDueReplacementsAsync(day.Schedule.EndsAt, 10)).Single();
        due.ExpireReplacements(day.Schedule.EndsAt).ShouldBeSuccess();

        due.Occurrences.Single().Should().BeEquivalentTo(
            new { ReplacementTrainerId = _colleague.Id, NeedsReplacement = false, AwaitsNewDate = false });
    }

    /// <summary>
    /// SES-38. One stored invitation covers a held class and one nobody teaches. Consent covers a selection whole,
    /// so it ends whole. The held class stays with its colleague and the other still awaits cover.
    /// </summary>
    [Fact]
    public async Task AnInvitationStoredOverAHeldAndAnOpenClass_EndsWhole()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, _colleague, _trainerAccount, [days[0].Id], Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, _colleague, session.Replacements.Single().Id, true, true,
            new Dictionary<TrainerId, TrainerCalendar> { [trainer.Id] = trainer },
            Moments.Now, _colleagueAccount).ShouldBeSuccess();
        await StoreAsync(store, session, trainer);
        var invitation = await StoreAnInvitationOfTheOtherColleagueAsync(store, session, days);
        await ReportAgainAsync(store, days);
        ActAs(_other, UserId.Generate());
        (await RunAsync(store, context => AcceptAsync(context, session.Id.Value, invitation.Value))).ShouldContainError(ErrorCodes.NotFound);

        var kept = await FindAsync(store, session);
        kept.ExpireReplacements(Moments.Now).ShouldBeSuccess();

        kept.Replacements.Single(item => item.Id == invitation).Outcome.Should().Be("Withdrawn");
        kept.Occurrences.OrderBy(day => day.Schedule.StartsAt).Select(day => (day.ReplacementTrainerId, day.NeedsReplacement))
            .Should().Equal((_colleague.Id, false), (null, true));
    }

    /// <summary>
    /// SES-36, SES-38. A held class whose absence an earlier version let its trainer report again is not theirs to
    /// take back. The colleague keeps the class and their time.
    /// </summary>
    /// <param name="administration">Whether the administration asks, rather than the trainer.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TakeBackAbsence_OfAHeldClassReportedAgain_IsRefused(bool administration)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer, day) = await StoreATaughtClassAsync(store);
        await ReportAgainAsync(store, day);
        ActAsTheOrganizer(session, administration);

        (await SlotAsync(store, day, administration)).CanTakeBack.Should().BeFalse();
        (await RunAsync(store, context => TakeBackAsync(context, Shown(session, day), administration)))
            .ShouldContainError(ErrorCodes.ConcurrencyConflict);

        (await FindAsync(store, session)).Occurrences.Single().ReplacementTrainerId.Should().Be(_colleague.Id);
        (await CommitmentsAsync(store, _colleague.Id)).Should().Equal(day.Id);
        (await CommitmentsAsync(store, trainer.Id)).Should().BeEmpty();
    }

    /// <summary>
    /// SES-37. A trainer who asks for a class they had reported missing again, under an earlier version, no longer
    /// leaves it to be postponed.
    /// </summary>
    [Fact]
    public async Task RequestReturn_AfterAnotherReport_KeepsTheColleagueTeaching()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer, day) = await StoreATaughtClassAsync(store);
        await ReportAgainAsync(store, day);
        ActAs(trainer.Id, _trainerAccount);

        (await RunAsync(store, context => RequestReturnAsync(context, Shown(session, day)))).ShouldBeSuccess();

        var kept = await FindAsync(store, session);
        kept.Occurrences.Single().NeedsReplacement.Should().BeFalse();
        kept.ExpireReplacements(day.Schedule.StartsAt).ShouldBeSuccess();
        kept.Occurrences.Single().Should().BeEquivalentTo(new { ReplacementTrainerId = _colleague.Id, AwaitsNewDate = false });
    }

    private void KnowTheOtherColleague()
    {
        var account = Guid.CreateVersion7();
        _trainers.Setup(query => query.FindAsync(_other.Value, It.IsAny<CancellationToken>())).ReturnsAsync(account);
        _accounts.Setup(query => query.IsVerifiedAsync(account, It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    // The colleague asked under an earlier version reads no card and cannot take the class.
    private async Task TheInvitationOffersNothingAsync(
        SchedulingStore store, TrainingSession session, TrainerReplacementId? invitation, bool pending)
    {
        ActAs(_other, UserId.Generate());
        await using var context = store.OpenSession();
        var page = await ReadAsync(context, administration: false);
        page.Items.Should().BeEmpty();
        page.TotalCount.Should().Be(0);
        if (pending)
        {
            (await RunAsync(store, other => AcceptAsync(other, session.Id.Value, invitation!.Value))).ShouldContainError(ErrorCodes.NotFound);
        }
    }

    // The domain no longer lets either row be written, so both are stored as the earlier version left them.
    private async Task<TrainerReplacementId> StoreAnInvitationOfTheOtherColleagueAsync(
        SchedulingStore store, TrainingSession session, TrainingOccurrence[] days)
    {
        var (source, _) = Sessions.PublishedOverTwoDays();
        TrainingSessionPlanningDomainService.ProposeReplacement(source, TrainerCalendar.OpenFor(_other),
            _trainerAccount, [.. source.Occurrences.Take(1).Select(day => day.Id)], Moments.Now).ShouldBeSuccess();
        var invitation = source.Replacements.Single();
        await using var earlier = store.OpenSession();
        var row = earlier.Entry(invitation);
        row.State = EntityState.Added;
        row.Property("_selection").CurrentValue = days.Select(day => day.Id).ToList();
        row.Property(nameof(TrainerReplacement.ExpiresAt)).CurrentValue = days.Min(day => day.Schedule.StartsAt);
        row.Property("TrainingSessionId").CurrentValue = session.Id;
        await earlier.SaveChangesAsync();
        return invitation.Id;
    }

    private static async Task ReportAgainAsync(SchedulingStore store, params TrainingOccurrence[] days)
    {
        var ids = days.Select(day => day.Id).ToList();
        await using var earlier = store.OpenSession();
        await earlier.Set<TrainingOccurrence>().Where(item => ids.Contains(item.Id))
            .ExecuteUpdateAsync(row => row.SetProperty(item => item.NeedsReplacement, true));
    }

    private static async Task<TrainingSession> FindAsync(SchedulingStore store, TrainingSession session)
    {
        await using var context = store.OpenSession();
        return (await new TrainingSessionRepository(context).GetPublishedAsync(session.Id))!;
    }

    /// <summary>Give a class up through the shared change or a host's use case.</summary>
    protected virtual Task<Result> GiveUpAsync(SchedulingDbContext context, OwnClassRequest request)
        => Change(context).GiveUpAsync(request, CancellationToken.None);
}
