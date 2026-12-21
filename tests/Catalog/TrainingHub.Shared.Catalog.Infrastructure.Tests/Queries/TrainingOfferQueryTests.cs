using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Domain.Tests.Helpers;
using TrainingHub.Shared.Catalog.Infrastructure.Queries;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Catalog.Infrastructure.Tests.Queries;

/// <summary>
/// The second question Scheduling asks the Catalog: whether a training is on offer (ADR 0119).
/// </summary>
/// <remarks>
/// Against SQLite rather than a substitute, because the answer is a join over two value-converted
/// identifiers and two closed-set statuses: a fake would answer in LINQ to objects and prove
/// nothing about translating any of them.
/// </remarks>
public sealed class TrainingOfferQueryTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private TrainingContext _context = null!;

    /// <summary>Opens the connection the database lives inside, and builds the schema on it.</summary>
    public async Task InitializeAsync()
    {
        await _connection.OpenAsync();

        _context = new TrainingContext(new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlite(_connection)
            .ReplaceService<IModelCustomizer, RowVersionWrittenByTheTest>()
            .Options);

        await _context.Database.EnsureCreatedAsync();
    }

    /// <summary>Closes the context and, with the connection, the database itself.</summary>
    public async Task DisposeAsync()
    {
        await _context.DisposeAsync();
        await _connection.DisposeAsync();
    }

    /// <summary>A published training of an active trainer is on offer.</summary>
    [Fact]
    public async Task APublishedTrainingOfAnActiveTrainer_IsOnOffer()
    {
        var training = await ATrainingAsync(Trainer());

        (await IsOnOfferAsync(training.Id.Value)).Should().BeTrue();
    }

    /// <summary>A training its trainer withdrew is not on offer.</summary>
    [Fact]
    public async Task AnUnpublishedTraining_IsNotOnOffer()
    {
        var training = await ATrainingAsync(Trainer(), training => training.Unpublish().ShouldBeSuccess());

        (await IsOnOfferAsync(training.Id.Value)).Should().BeFalse();
    }

    /// <summary>A training an administrator withheld is not on offer.</summary>
    [Fact]
    public async Task AWithheldTraining_IsNotOnOffer()
    {
        var training = await ATrainingAsync(
            Trainer(),
            training => training.Withhold(WithholdingReason.Create("Misleading claims.").ShouldBeSuccess()).ShouldBeSuccess());

        (await IsOnOfferAsync(training.Id.Value)).Should().BeFalse();
    }

    /// <summary>
    /// A published training of a suspended trainer is not on offer: the training's own status says
    /// published, and only the join to its trainer says otherwise.
    /// </summary>
    [Fact]
    public async Task APublishedTrainingOfASuspendedTrainer_IsNotOnOffer()
    {
        var trainer = Trainer();
        var training = await ATrainingAsync(trainer);
        trainer.Suspend(SuspensionReason.Create("Repeated breaches.").ShouldBeSuccess()).ShouldBeSuccess();
        await _context.SaveChangesAsync();

        training.Status.Should().Be(TrainingStatus.Published);
        (await IsOnOfferAsync(training.Id.Value)).Should().BeFalse();
    }

    /// <summary>An identifier no training answers to is not on offer.</summary>
    [Fact]
    public async Task AnIdentifierNoTrainingAnswersTo_IsNotOnOffer()
        => (await IsOnOfferAsync(Guid.NewGuid())).Should().BeFalse();

    /// <summary>
    /// The empty identifier is not on offer, answered without asking the database rather than
    /// thrown out of <c>TrainingId.Create</c>.
    /// </summary>
    [Fact]
    public async Task TheEmptyIdentifier_IsNotOnOffer_WithoutAskingTheDatabase()
    {
        await using var unconnected = new TrainingContext(
            new DbContextOptionsBuilder<TrainingContext>()
                // A syntactically valid connection string nothing will ever open.
                .UseSqlServer("Server=unreachable;Database=unused;Integrated Security=false;User Id=nobody;Password=nothing;TrustServerCertificate=true")
                .Options);

        (await new TrainingOfferQuery(unconnected).IsOnOfferAsync(Guid.Empty)).Should().BeFalse();
    }

    /// <summary>
    /// Asked about several trainings at once, the Catalog names those on offer and leaves out the
    /// one its trainer withdrew, the one withheld, the one of a suspended trainer and the one it
    /// never held, in one answer (ADR 0185).
    /// </summary>
    [Fact]
    public async Task OfSeveralTrainings_OnlyThoseOnOfferAreNamed()
    {
        var offered = await ATrainingAsync(Trainer());
        var alsoOffered = await ATrainingAsync(Trainer("grace.hopper@example.com"));
        var withdrawn = await ATrainingAsync(Trainer("alan.turing@example.com"), training => training.Unpublish().ShouldBeSuccess());
        var withheld = await ATrainingAsync(
            Trainer("edsger.dijkstra@example.com"),
            training => training.Withhold(WithholdingReason.Create("Misleading claims.").ShouldBeSuccess()).ShouldBeSuccess());
        var suspendedTrainer = Trainer("barbara.liskov@example.com");
        var ofASuspendedTrainer = await ATrainingAsync(suspendedTrainer);
        suspendedTrainer.Suspend(SuspensionReason.Create("Repeated breaches.").ShouldBeSuccess()).ShouldBeSuccess();
        await _context.SaveChangesAsync();

        var onOffer = await new TrainingOfferQuery(_context).FindOnOfferAsync(
        [
            offered.Id.Value, alsoOffered.Id.Value, withdrawn.Id.Value, withheld.Id.Value,
            ofASuspendedTrainer.Id.Value, Guid.NewGuid(), offered.Id.Value, Guid.Empty
        ]);

        onOffer.Should().BeEquivalentTo([offered.Id.Value, alsoOffered.Id.Value]);
    }

    /// <summary>
    /// Asked about no training, or about the empty identifier alone, the Catalog names none on
    /// offer and none withheld, without asking the database.
    /// </summary>
    [Fact]
    public async Task OfNoTraining_NoneIsNamed_WithoutAskingTheDatabase()
    {
        await using var unconnected = new TrainingContext(
            new DbContextOptionsBuilder<TrainingContext>()
                // A syntactically valid connection string nothing will ever open.
                .UseSqlServer("Server=unreachable;Database=unused;Integrated Security=false;User Id=nobody;Password=nothing;TrustServerCertificate=true")
                .Options);
        var catalog = new TrainingOfferQuery(unconnected);

        (await catalog.FindOnOfferAsync([])).Should().BeEmpty();
        (await catalog.FindOnOfferAsync([Guid.Empty])).Should().BeEmpty();
        (await catalog.FindWithheldAsync([])).Should().BeEmpty();
        (await catalog.FindWithheldAsync([Guid.Empty])).Should().BeEmpty();
    }

    /// <summary>
    /// Asked which of several trainings the administration withholds, the Catalog names the
    /// withheld ones alone, whether they were published or not before and whatever the standing of
    /// their trainer. It leaves out the one on offer, the one its trainer withdrew, the one
    /// released since and the one it never held, in one answer (ADR 0187).
    /// </summary>
    [Fact]
    public async Task OfSeveralTrainings_OnlyThoseWithheldAreNamed()
    {
        var offered = await ATrainingAsync(Trainer());
        var withdrawn = await ATrainingAsync(Trainer("alan.turing@example.com"), training => training.Unpublish().ShouldBeSuccess());
        var withheld = await ATrainingAsync(Trainer("edsger.dijkstra@example.com"), Withhold);
        var withheldOnceWithdrawn = await ATrainingAsync(Trainer("grace.hopper@example.com"), training =>
        {
            training.Unpublish().ShouldBeSuccess();
            Withhold(training);
        });
        var released = await ATrainingAsync(Trainer("barbara.liskov@example.com"), training =>
        {
            Withhold(training);
            training.Release().ShouldBeSuccess();
        });
        var suspendedTrainer = Trainer("donald.knuth@example.com");
        var withheldOfASuspendedTrainer = await ATrainingAsync(suspendedTrainer, Withhold);
        suspendedTrainer.Suspend(SuspensionReason.Create("Repeated breaches.").ShouldBeSuccess()).ShouldBeSuccess();
        await _context.SaveChangesAsync();

        var named = await new TrainingOfferQuery(_context).FindWithheldAsync(
        [
            offered.Id.Value, withdrawn.Id.Value, withheld.Id.Value, withheldOnceWithdrawn.Id.Value, released.Id.Value,
            withheldOfASuspendedTrainer.Id.Value, Guid.NewGuid(), withheld.Id.Value, Guid.Empty
        ]);

        named.Should().BeEquivalentTo(
            [withheld.Id.Value, withheldOnceWithdrawn.Id.Value, withheldOfASuspendedTrainer.Id.Value]);
    }

    private Task<bool> IsOnOfferAsync(Guid trainingId) => new TrainingOfferQuery(_context).IsOnOfferAsync(trainingId);

    private static void Withhold(Training training) =>
        training.Withhold(WithholdingReason.Create("Misleading claims.").ShouldBeSuccess()).ShouldBeSuccess();

    private static Trainer Trainer(string contactEmail = "ada.lovelace@example.com") =>
        new TrainerBuilder()
            .WithFirstname("Ada")
            .WithLastname("Lovelace")
            .WithContactEmail(contactEmail)
            .Build();

    private async Task<Training> ATrainingAsync(Trainer trainer, Action<Training>? then = null)
    {
        _context.Trainers.Add(trainer);
        var training = await new TrainingBuilder().WithTrainerId(trainer.Id.Value).BuildValidAsync();
        then?.Invoke(training);
        _context.Trainings.Add(training);
        await _context.SaveChangesAsync();

        return training;
    }
}
