using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Common.Results;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Cancel;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeDelivery;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeEnrollmentPeriod;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeMinimumParticipants;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeOccurrenceSchedule;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangePrice;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Discard;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.PlanOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Publish;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RemoveOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RescheduleOccurrence;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Unpublish;
using TrainingHub.Shared;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;

/// <summary>
/// Everything a command of the Scheduling context runs against.
/// </summary>
/// <remarks>
/// The repositories and the unit of work are the production ones over a database that lives for
/// one test. What stands in is only what belongs to somebody else: the Catalog's answers to which
/// trainer owns a training and whether it is on offer, the caller, and the clock.
/// </remarks>
public sealed class TrainingSessionCommandTestFixture : IAsyncDisposable
{
    private readonly SchedulingStore _store;
    private readonly Dictionary<Guid, TrainerId> _trainingOwners = [];
    private readonly Dictionary<Guid, SuggestedTrainingPrice> _suggestedPrices = [];

    private TrainingSessionCommandTestFixture(SchedulingStore store) => _store = store;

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
    public static async Task<TrainingSessionCommandTestFixture> CreateAsync()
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

    /// <summary>Handles one command in a scope of its own, as a request would.</summary>
    /// <param name="command">The command.</param>
    /// <param name="saveFails">The exception the save throws, to play a lost race.</param>
    /// <returns>What the handler answered.</returns>
    public async Task<Result> SendAsync(ICommand<Result> command, Exception? saveFails = null)
    {
        ArgumentNullException.ThrowIfNull(command);

        await using var context = _store.OpenSession();
        ISchedulingUnitOfWork unitOfWork = saveFails is null
            ? new SchedulingUnitOfWork(context)
            : new FailingUnitOfWork(saveFails);
        var sessions = new TrainingSessionRepository(context);
        var caller = new SignedInUser(Caller, CallerAccount);

        return command switch
        {
            CreateTrainingSessionCommand create => await new CreateTrainingSessionCommandHandler(
                sessions, new TrainingOwners(_trainingOwners), new IndicativePrices(_suggestedPrices), caller, unitOfWork)
                .Handle(create, CancellationToken.None),
            PlanTrainingOccurrenceCommand plan => await new PlanTrainingOccurrenceCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, new FixedClock(Moments.Now), unitOfWork)
                .Handle(plan, CancellationToken.None),
            ChangeTrainingSessionDeliveryCommand delivery => await new ChangeTrainingSessionDeliveryCommandHandler(
                sessions, caller, unitOfWork)
                .Handle(delivery, CancellationToken.None),
            ChangeTrainingSessionEnrollmentPeriodCommand enrollment => await new ChangeTrainingSessionEnrollmentPeriodCommandHandler(
                sessions, caller, new FixedClock(Moments.Now), unitOfWork)
                .Handle(enrollment, CancellationToken.None),
            ChangeTrainingSessionMinimumParticipantsCommand minimum => await new ChangeTrainingSessionMinimumParticipantsCommandHandler(
                sessions, caller, unitOfWork)
                .Handle(minimum, CancellationToken.None),
            ChangeTrainingSessionPriceCommand price => await new ChangeTrainingSessionPriceCommandHandler(
                sessions, caller, unitOfWork)
                .Handle(price, CancellationToken.None),
            PublishTrainingSessionCommand publish => await new PublishTrainingSessionCommandHandler(
                sessions, caller, new CatalogOffer(TrainingsAreOnOffer), new FixedClock(Moments.Now), unitOfWork)
                .Handle(publish, CancellationToken.None),
            CancelTrainingSessionCommand cancel => await new CancelTrainingSessionCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, new FixedClock(Moments.Now), unitOfWork)
                .Handle(cancel, CancellationToken.None),
            DiscardTrainingSessionCommand discard => await new DiscardTrainingSessionCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, unitOfWork)
                .Handle(discard, CancellationToken.None),
            ChangeTrainingOccurrenceScheduleCommand move => await new ChangeTrainingOccurrenceScheduleCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, new FixedClock(Moments.Now), unitOfWork)
                .Handle(move, CancellationToken.None),
            RemoveTrainingOccurrenceCommand remove => await new RemoveTrainingOccurrenceCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, unitOfWork)
                .Handle(remove, CancellationToken.None),
            RescheduleTrainingOccurrenceCommand reschedule => await new RescheduleTrainingOccurrenceCommandHandler(
                sessions, new TrainerCalendarRepository(context), caller, new FixedClock(Moments.Now), unitOfWork)
                .Handle(reschedule, CancellationToken.None),
            UnpublishTrainingSessionCommand unpublish => await new UnpublishTrainingSessionCommandHandler(
                sessions, caller, new FixedClock(Moments.Now), unitOfWork)
                .Handle(unpublish, CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(command), command.GetType().Name, "No handler is wired for that command.")
        };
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
