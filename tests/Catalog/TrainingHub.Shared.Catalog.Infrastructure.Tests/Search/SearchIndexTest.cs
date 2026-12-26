using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using TrainingHub.Shared.Catalog.Infrastructure.Search;
using TrainingHub.Shared.Catalog.Infrastructure.Tests.Queries;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Interceptors;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore.Search;
using Xunit;

namespace TrainingHub.Shared.Catalog.Infrastructure.Tests.Search;

/// <summary>
/// A database the search index actually lives in, for the two suites that read it back.
/// </summary>
/// <remarks>
/// Against a database rather than a substitute, because everything worth asserting here is a
/// translation: the cascade that takes a training's tokens with it, the single statement that flips
/// a whole catalog, and the composed <c>EXISTS</c> per word. A fake indexer would agree with any
/// of those and prove none of them.
/// <para>
/// SQLite over the in-memory provider for the reason <c>TrainerNamesQueryTests</c> gives: the
/// in-memory provider answers in LINQ to objects and cannot query a complex property at all
/// (ADR 0032). The schema comes from the model rather than from the migrations, which are scaffolded
/// for SQL Server.
/// </para>
/// </remarks>
public abstract class SearchIndexTest : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    private DateTimeOffset _lastPublication = new(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The session every fact in these suites reads and writes through.</summary>
    protected TrainingContext Context { get; private set; } = null!;

    /// <summary>The adapter under test, or the one that fills the index for the reader's facts.</summary>
    protected TrainingSearchIndexer Indexer { get; private set; } = null!;

    /// <summary>Opens the connection the database lives inside, and builds the schema on it.</summary>
    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();

        Context = new TrainingContext(new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlite(_connection)
            .ReplaceService<IModelCustomizer, RowVersionWrittenByTheTest>()
            // The production interceptor, on a clock that moves a full second per reading: every
            // training carries its own CreatedOn, so a fact about the first publication cannot pass
            // by reading the creation instead (ADR 0226).
            .AddInterceptors(new AuditableEntitiesInterceptor(new SteppingClock()))
            .Options);

        await Context.Database.EnsureCreatedAsync();

        Indexer = new TrainingSearchIndexer(Context);
    }

    /// <summary>Closes the context and, with the connection, the database itself.</summary>
    public async Task DisposeAsync()
    {
        await Context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    /// <summary>Adds a trainer, in good standing unless asked otherwise.</summary>
    protected async Task<Trainer> GivenTrainerAsync(bool suspended = false)
    {
        var trainer = new TrainerBuilder()
            .WithFirstname("Ada")
            .WithLastname("Lovelace")
            .WithContactEmail($"ada.{Guid.NewGuid():N}@example.com")
            .Build();

        if (suspended)
        {
            trainer.Suspend(SuspensionReason.Create("Repeated policy breaches.").ShouldBeSuccess());
        }

        Context.Trainers.Add(trainer);
        await Context.SaveChangesAsync();

        return trainer;
    }

    /// <summary>Adds a training under that trainer, on offer unless asked otherwise.</summary>
    /// <remarks>
    /// Published at once, a second after the one before it unless an instant is given, so that the
    /// "newest" order (ADR 0071) has distinct dates to sort. One that is not on offer was taken back
    /// to a draft, and <see cref="GivenDraftAsync"/> adds the one nobody ever published.
    /// </remarks>
    protected async Task<Training> GivenTrainingAsync(
        Trainer owner,
        string title,
        bool published = true,
        string[]? topics = null,
        DateTimeOffset? publishedOn = null)
    {
        ArgumentNullException.ThrowIfNull(owner);

        _lastPublication = publishedOn ?? _lastPublication.AddSeconds(1);

        var builder = new TrainingBuilder()
            .At(_lastPublication)
            .WithTitle(title)
            .WithTrainerId(owner.Id.Value);

        if (topics is not null)
        {
            builder = builder.WithTopics(topics);
        }

        var training = (await builder.BuildAsync()).ShouldBeSuccess();

        if (!published)
        {
            training.Unpublish().ShouldBeSuccess();
        }

        Context.Trainings.Add(training);
        await Context.SaveChangesAsync();

        return training;
    }

    /// <summary>Adds a draft that holds a title and nothing else.</summary>
    protected async Task<Training> GivenDraftAsync(Trainer owner, string title)
    {
        ArgumentNullException.ThrowIfNull(owner);

        var training = await new TrainingBuilder()
            .WithTitle(title)
            .WithTrainerId(owner.Id.Value)
            .BuildDraftAsync();

        Context.Trainings.Add(training);
        await Context.SaveChangesAsync();

        return training;
    }

    /// <summary>Gives a stored draft everything a publication asks for.</summary>
    protected Task CompleteAsync(Training training) =>
        ChangeAsync(training, async stored =>
        {
            var complete = await new TrainingBuilder().BuildValidAsync();

            return await stored.EditAsync(
                stored.Title,
                complete.Description,
                complete.Prerequisites,
                complete.AcquiredSkills,
                complete.Topics,
                complete.IndicativePrice,
                new TrainingBuilder().CreateTitleCheckerMock().Object);
        });

    /// <summary>Changes a stored training through its own behavior, and commits it.</summary>
    /// <remarks>
    /// The index follows the write model, so a fact about it starts by moving the write model. The
    /// tracker is left alone: several operations can share one session, and some suites are about that.
    /// </remarks>
    protected async Task ChangeAsync(Training training, Func<Training, Task<Result>> change)
    {
        ArgumentNullException.ThrowIfNull(training);
        ArgumentNullException.ThrowIfNull(change);

        var stored = await Context.Trainings.SingleAsync(candidate => candidate.Id == training.Id);

        (await change(stored)).ShouldBeSuccess();
        await Context.SaveChangesAsync();
    }

    /// <summary>Publishes a stored draft, for a trainer with room and in good standing.</summary>
    protected Task PublishAsync(Training training, DateTimeOffset? on = null)
    {
        var builder = new TrainingBuilder();

        return ChangeAsync(training, stored => stored.PublishAsync(
            on ?? DateTimeOffset.UtcNow,
            builder.CreateTrainerStandingMock().Object,
            builder.CreateTrainingCounterMock().Object));
    }

    /// <summary>Unpublishes a stored training.</summary>
    protected Task UnpublishAsync(Training training) =>
        ChangeAsync(training, stored => Task.FromResult(stored.Unpublish()));

    /// <summary>Suspends a stored trainer.</summary>
    protected async Task SuspendAsync(Trainer trainer)
    {
        ArgumentNullException.ThrowIfNull(trainer);

        var stored = await Context.Trainers.SingleAsync(candidate => candidate.Id == trainer.Id);

        stored.Suspend(SuspensionReason.Create("Repeated policy breaches.").ShouldBeSuccess()).ShouldBeSuccess();
        await Context.SaveChangesAsync();
    }

    /// <summary>Reinstates a stored trainer.</summary>
    protected async Task ReinstateAsync(Trainer trainer)
    {
        ArgumentNullException.ThrowIfNull(trainer);

        var stored = await Context.Trainers.SingleAsync(candidate => candidate.Id == trainer.Id);

        stored.Reinstate().ShouldBeSuccess();
        await Context.SaveChangesAsync();
    }

    /// <summary>
    /// Reads one entry back, tokens and topics included, without the tracker answering from memory.
    /// </summary>
    protected async Task<TrainingSearchEntry?> EntryOfAsync(Guid trainingId)
    {
        Context.ChangeTracker.Clear();

        return await Context.Set<TrainingSearchEntry>()
            .Include(entry => entry.Terms)
            .Include(entry => entry.Topics)
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.TrainingId == trainingId);
    }

    /// <summary>
    /// A clock that moves a full second per reading, so what is saved first is older — by enough
    /// that no rounding anywhere can make two instants one.
    /// </summary>
    private sealed class SteppingClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now = _now.AddSeconds(1);
    }
}
