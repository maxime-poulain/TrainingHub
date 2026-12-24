using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Scheduling.Application.Settlements;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.MakeUpAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Settlements;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Settlements;

/// <summary>
/// ENR-100. The places nobody confirmed in time, given back by the worker that settles closed enrollments (ADR 0211).
/// </summary>
public sealed class MakeUpSettlementTests : IAsyncLifetime
{
    private readonly CapturedLog<EnrollmentSettlementWorker> _log = new();
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>A place is due at its deadline and not a tick before, a class confirmed never is, and a second pass finds nothing.</summary>
    [Fact]
    public async Task OnlyALapsedPlace_IsGivenBack()
    {
        var unanswered = await ProposedAsync(confirm: false);
        var booked = await ProposedAsync(confirm: true);
        var deadline = unanswered.Asked + MakeUp.ConfirmationDelay;

        (await SettleAsync(deadline.AddTicks(-1))).Should().Be(0);
        (await PlacesAsync(unanswered)).Should().Be((1, 1));

        (await SettleAsync(deadline)).Should().Be(1);
        (await PlacesAsync(unanswered)).Should().Be((0, 0));
        (await PlacesAsync(booked)).Should().Be((1, 1));
        (await MakeUpAsync(unanswered)).Should().BeEquivalentTo(
            new { Status = MakeUpStatus.Requested, Seat = (DeliveryChoice?)null, ConfirmBy = (DateTimeOffset?)deadline });
        (await MakeUpAsync(unanswered)).SpentProposals.Count.Should().Be(1);
        (await MakeUpAsync(booked)).Status.Should().Be(MakeUpStatus.Booked);

        (await SettleAsync(deadline.AddMinutes(1))).Should().Be(0);
    }

    /// <summary>
    /// ADR 0211. A proposal made before places were held did not keep its session from being discarded. It holds nothing,
    /// so its silence is settled once and for free.
    /// </summary>
    [Fact]
    public async Task AnOldProposal_WhoseSessionIsGone_IsSettledOnce()
    {
        var scene = await ProposedAsync(confirm: false);
        await PublishedSessions.DiscardTheHostOfAnOldProposalAsync(_store, scene);
        var deadline = scene.Asked + MakeUp.ConfirmationDelay;

        (await SettleAsync(deadline)).Should().Be(1);

        (await MakeUpAsync(scene)).Should().BeEquivalentTo(
            new { Status = MakeUpStatus.Requested, ConfirmBy = (DateTimeOffset?)deadline, SpentProposals = SpentProposals.None });
        (await SettleAsync(deadline.AddMinutes(1))).Should().Be(0);
    }

    /// <summary>A place held in a session that is not found is a defect, never settled in silence.</summary>
    [Fact]
    public async Task APlaceHeld_InASessionThatIsGone_IsADefect()
    {
        var scene = await ProposedAsync(confirm: false);
        await PublishedSessions.DiscardTheHostOfAnOldProposalAsync(_store, scene);
        await _store.ExecuteAsync($"UPDATE [MakeUp] SET [Seat] = 'Onsite'");

        var settle = () => SettleAsync(scene.Asked + MakeUp.ConfirmationDelay);

        await settle.Should().ThrowAsync<InvalidOperationException>();
        (await MakeUpAsync(scene)).Status.Should().Be(MakeUpStatus.Proposed);
    }

    /// <summary>
    /// A session whose save fails, for a lost race or for anything else, keeps neither the other places nor the closed
    /// enrollments waiting.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASessionThatFails_DoesNotStopTheOthers(bool conflict)
    {
        List<MakeUpScene> scenes = [await ProposedAsync(confirm: false), await ProposedAsync(confirm: false), await ProposedAsync(confirm: false)];
        Guid broken;
        await using (var context = _store.OpenSession())
        {
            // The first one the worker meets, so that the others come after its failure.
            broken = (await new MakeUpRepository(context).GetHostsOfLapsedProposalsAsync(scenes[0].Asked + MakeUp.ConfirmationDelay))[0].Value;
        }

        var sound = scenes.Where(scene => scene.Host != broken).ToList();
        var failure = new FailToSave(broken, conflict
            ? new ConcurrencyConflictException("Somebody confirmed first.", new InvalidOperationException())
            : new InvalidOperationException("This session cannot be stored."));
        await using var services = Services(scenes[0].Asked + MakeUp.ConfirmationDelay, failure);
        using var worker = new EnrollmentSettlementWorker(services.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new EnrollmentSettlementOptions { PollInterval = TimeSpan.FromHours(1) }), TimeProvider.System, _log);

        await worker.StartAsync(CancellationToken.None);
        await failure.Settling.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.StopAsync(CancellationToken.None);

        foreach (var scene in sound)
        {
            (await PlacesAsync(scene)).Should().Be((0, 0));
        }

        (await PlacesAsync(scenes.Single(scene => scene.Host == broken))).Should().Be((1, 1), "it is still due at the next poll");
        _log.Lines.Should().ContainSingle().Which.Level.Should().Be(conflict ? LogLevel.Information : LogLevel.Error);
    }

    private async Task<MakeUpScene> ProposedAsync(bool confirm)
    {
        var member = UserId.Generate();
        var scene = await PublishedSessions.MissedClassAsync(_store, member);
        await PublishedSessions.BookMakeUpAsync(_store, scene, member, confirm);

        return scene;
    }

    private async Task<int> SettleAsync(DateTimeOffset now)
    {
        await using var services = Services(now, new FailToSave(Guid.Empty, new InvalidOperationException()));
        IReadOnlyList<TrainingSessionId> due;
        await using (var scope = services.CreateAsyncScope())
        {
            due = await scope.ServiceProvider.GetRequiredService<MakeUpSettlement>().FindDueAsync();
        }

        foreach (var host in due)
        {
            await using var scope = services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<MakeUpSettlement>().SettleAsync(host);
        }

        return due.Count;
    }

    private async Task<(int Onsite, int Guests)> PlacesAsync(MakeUpScene scene)
    {
        await using var context = _store.OpenSession();
        var occupancy = (await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(scene.Host)))!.Occurrences.Single().Occupancy;

        return (occupancy.Onsite, occupancy.OnsiteGuests);
    }

    private async Task<MakeUp> MakeUpAsync(MakeUpScene scene)
    {
        await using var context = _store.OpenSession();
        var enrollment = EnrollmentId.Create(scene.Enrollment);

        return await context.MakeUps.AsNoTracking().SingleAsync(makeUp => makeUp.EnrollmentId == enrollment);
    }

    private ServiceProvider Services(DateTimeOffset now, FailToSave failure)
        => new ServiceCollection()
            .AddSingleton<TimeProvider>(new ManualClock(now))
            .AddScoped(_ => _store.OpenSession(failure))
            .AddScoped<IMakeUpRepository, MakeUpRepository>()
            .AddScoped<ITrainingSessionRepository, TrainingSessionRepository>()
            .AddScoped<ITrainerCalendarRepository, TrainerCalendarRepository>()
            .AddScoped<ISchedulingUnitOfWork, SchedulingUnitOfWork>()
            .AddScoped<MakeUpSettlement>()
            .AddScoped(provider =>
            {
                // Asked for once every lapsed place has been tried.
                failure.Settling.TrySetResult();
                return ActivatorUtilities.CreateInstance<EnrollmentSettlement>(provider);
            })
            .AddScoped<IEnrollmentRepository, EnrollmentRepository>()
            .AddSingleton<IParticipantVerification>(new ParticipantVerifications())
            .AddSingleton(Mock.Of<ITrainerIdentityQuery>())
            .AddScoped<WaitingPrioritySettlement>()
            .BuildServiceProvider(validateScopes: true);

    /// <summary>Refuses to give back the places of one session, as a lost race or an unreadable row would.</summary>
    private sealed class FailToSave(Guid sessionId, Exception exception) : SaveChangesInterceptor
    {
        public TaskCompletionSource Settling { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
            => eventData.Context!.ChangeTracker.Entries<MakeUp>().Any(entry => entry.Entity.Host?.TrainingSessionId.Value == sessionId)
                ? throw exception
                : ValueTask.FromResult(result);
    }
}
