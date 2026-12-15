using TrainingHub.DDD.Scheduling.Application.Services.TrainingSessionServices;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Helpers;

/// <summary>
/// Everything a use case of <see cref="TrainingSessionApplicationService"/> runs against.
/// </summary>
/// <remarks>
/// The repositories and the unit of work are the production ones over a database that lives for
/// one test. What stands in is only what belongs to somebody else: the Catalog's answers to which
/// trainer owns a training and whether it is on offer, the caller, and the clock.
/// </remarks>
public sealed class TrainingSessionServiceTestFixture : IAsyncDisposable
{
    private readonly SchedulingStore _store;
    private readonly Dictionary<Guid, TrainerId> _trainingOwners = [];
    private readonly Dictionary<Guid, SuggestedTrainingPrice> _suggestedPrices = [];

    private TrainingSessionServiceTestFixture(SchedulingStore store) => _store = store;

    /// <summary>Whether the Catalog answers that a training is on offer; every training is, until a test says otherwise.</summary>
    public bool TrainingsAreOnOffer { get; set; } = true;

    /// <summary>The trainer the use cases run as, until a test says otherwise.</summary>
    public TrainerId Caller { get; private set; } = TrainerId.Generate();

    /// <summary>
    /// The account behind <see cref="Caller"/>: the one that acts, as when it cancels a session,
    /// and never the one that names the trainer.
    /// </summary>
    public UserId CallerAccount { get; } = UserId.Create(Guid.NewGuid());

    /// <summary>Builds the database the fixture runs against.</summary>
    /// <returns>The fixture.</returns>
    public static async Task<TrainingSessionServiceTestFixture> CreateAsync()
        => new(await SchedulingStore.CreateAsync());

    /// <summary>Declares a training of the Catalog, owned by an account.</summary>
    /// <param name="owner">The trainer who owns it.</param>
    /// <returns>The identifier of the training.</returns>
    public Guid ATrainingOwnedBy(TrainerId owner)
    {
        ArgumentNullException.ThrowIfNull(owner);

        var trainingId = Guid.NewGuid();
        _trainingOwners.Add(trainingId, owner);

        return trainingId;
    }

    /// <summary>Makes the Catalog answer that a training suggests a price (ADR 0125).</summary>
    /// <param name="trainingId">The training.</param>
    /// <param name="amountExcludingVat">The suggested amount excluding VAT.</param>
    /// <param name="vatRate">The VAT rate, in percent.</param>
    public void SuggestsAPrice(Guid trainingId, decimal amountExcludingVat, int vatRate)
        => _suggestedPrices[trainingId] = new SuggestedTrainingPrice(amountExcludingVat, vatRate);

    /// <summary>Makes the following use cases run as another trainer.</summary>
    /// <returns>That trainer.</returns>
    public TrainerId SignInAsAnotherTrainer() => Caller = TrainerId.Generate();

    /// <summary>Runs one use case in a scope of its own, as a request would.</summary>
    /// <typeparam name="TResult">What the use case answers.</typeparam>
    /// <param name="useCase">The use case.</param>
    /// <param name="saveFails">The exception the save throws, to play a lost race.</param>
    /// <returns>What the use case answered.</returns>
    public async Task<TResult> RunAsync<TResult>(
        Func<ITrainingSessionApplicationService, Task<TResult>> useCase,
        Exception? saveFails = null)
    {
        ArgumentNullException.ThrowIfNull(useCase);

        await using var context = _store.OpenSession();
        ISchedulingUnitOfWork unitOfWork = saveFails is null
            ? new SchedulingUnitOfWork(context)
            : new FailingUnitOfWork(saveFails);

        var service = new TrainingSessionApplicationService(
            new TrainingSessionRepository(context),
            new TrainerCalendarRepository(context),
            new TrainingOwners(_trainingOwners),
            new IndicativePrices(_suggestedPrices),
            new CatalogOffer(TrainingsAreOnOffer),
            new SignedInUser(Caller, CallerAccount),
            new FixedClock(Moments.Now),
            unitOfWork);

        return await useCase(service);
    }

    /// <summary>Reads a session back through a session of its own.</summary>
    /// <param name="trainingSessionId">The session to read.</param>
    /// <returns>The session as stored, or <see langword="null"/>.</returns>
    public async Task<TrainingSession?> ReadSessionAsync(Guid trainingSessionId)
    {
        await using var context = _store.OpenSession();

        return await new TrainingSessionRepository(context).GetByIdAsync(TrainingSessionId.Create(trainingSessionId));
    }

    /// <summary>Reads a calendar back through a session of its own.</summary>
    /// <param name="trainerId">The trainer whose calendar to read.</param>
    /// <returns>The calendar as stored, or <see langword="null"/>.</returns>
    public async Task<TrainerCalendar?> ReadCalendarAsync(TrainerId trainerId)
    {
        await using var context = _store.OpenSession();

        return await new TrainerCalendarRepository(context).GetByTrainerIdAsync(trainerId);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _store.DisposeAsync();

    private sealed class TrainingOwners(Dictionary<Guid, TrainerId> owners) : ITrainingOwnerQuery
    {
        public Task<Guid?> GetOwnerIdAsync(Guid trainingId, CancellationToken cancellationToken = default)
            => Task.FromResult(owners.GetValueOrDefault(trainingId)?.Value);
    }

    private sealed class IndicativePrices(Dictionary<Guid, SuggestedTrainingPrice> prices) : ITrainingIndicativePriceQuery
    {
        public Task<SuggestedTrainingPrice?> FindIndicativePriceAsync(Guid trainingId, CancellationToken cancellationToken = default)
            => Task.FromResult(prices.GetValueOrDefault(trainingId));
    }

    private sealed class CatalogOffer(bool isOnOffer) : ITrainingOffer
    {
        public Task<bool> IsOnOfferAsync(TrainingId trainingId, CancellationToken cancellationToken = default)
            => Task.FromResult(isOnOffer);
    }

    // The account answers who acted; the trainer, whose session it is. Scheduling never asks the
    // first for the second, and the two are different values here so a mix-up cannot pass.
    private sealed class SignedInUser(TrainerId trainerId, UserId account) : ICurrentUserService
    {
        public Guid UserId => account.Value;

        public bool IsTrainer => true;

        public Guid TrainerId => trainerId.Value;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FailingUnitOfWork(Exception exception) : ISchedulingUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
            => Task.FromException<int>(exception);
    }
}
