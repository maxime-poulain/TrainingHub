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
/// one test. What stands in is only what belongs to somebody else: the Catalog's answers to whose
/// a training is and whether it is on offer, the caller, and the clock.
/// </remarks>
public sealed class TrainingSessionServiceTestFixture : IAsyncDisposable
{
    private readonly SchedulingStore _store;
    private readonly Dictionary<Guid, UserId> _trainingOwners = [];

    private TrainingSessionServiceTestFixture(SchedulingStore store) => _store = store;

    /// <summary>Whether the Catalog answers that a training is on offer; every training is, until a test says otherwise.</summary>
    public bool TrainingsAreOnOffer { get; set; } = true;

    /// <summary>The trainer the use cases run as, until a test says otherwise.</summary>
    public UserId Caller { get; private set; } = UserId.Generate();

    /// <summary>Builds the database the fixture runs against.</summary>
    /// <returns>The fixture.</returns>
    public static async Task<TrainingSessionServiceTestFixture> CreateAsync()
        => new(await SchedulingStore.CreateAsync());

    /// <summary>Declares a training of the Catalog, owned by an account.</summary>
    /// <param name="owner">The account that owns it.</param>
    /// <returns>The identifier of the training.</returns>
    public Guid ATrainingOwnedBy(UserId owner)
    {
        ArgumentNullException.ThrowIfNull(owner);

        var trainingId = Guid.NewGuid();
        _trainingOwners.Add(trainingId, owner);

        return trainingId;
    }

    /// <summary>Makes the following use cases run as another trainer.</summary>
    /// <returns>That trainer.</returns>
    public UserId SignInAsAnotherTrainer() => Caller = UserId.Generate();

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
            new CatalogOffer(TrainingsAreOnOffer),
            new SignedInUser(Caller),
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
    public async Task<TrainerCalendar?> ReadCalendarAsync(UserId trainerId)
    {
        await using var context = _store.OpenSession();

        return await new TrainerCalendarRepository(context).GetByTrainerIdAsync(trainerId);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _store.DisposeAsync();

    private sealed class TrainingOwners(Dictionary<Guid, UserId> owners) : ITrainingOwnerAccountQuery
    {
        public Task<UserId?> GetOwnerAccountIdAsync(Guid trainingId, CancellationToken cancellationToken = default)
            => Task.FromResult(owners.GetValueOrDefault(trainingId));
    }

    private sealed class CatalogOffer(bool isOnOffer) : ITrainingOffer
    {
        public Task<bool> IsOnOfferAsync(TrainingId trainingId, CancellationToken cancellationToken = default)
            => Task.FromResult(isOnOffer);
    }

    private sealed class SignedInUser(UserId userId) : ICurrentUserService
    {
        public Guid UserId => userId.Value;

        public Guid TrainerId => throw new InvalidOperationException(
            "Scheduling names a trainer by their account, never by the Catalog's trainer identifier.");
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
