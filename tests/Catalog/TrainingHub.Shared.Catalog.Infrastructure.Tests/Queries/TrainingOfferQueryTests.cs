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

    /// <summary>Only moderation hides a historical title. Every unavailable offer loses its link.</summary>
    [Fact]
    public async Task Visibility_DistinguishesModerationFromWithdrawalAndSuspension()
    {
        var offered = await ATrainingAsync(Trainer());
        var withdrawn = await ATrainingAsync(Trainer(), item => item.Unpublish().ShouldBeSuccess());
        var withheld = await ATrainingAsync(Trainer(), item =>
            item.Withhold(WithholdingReason.Create("Misleading claims.").ShouldBeSuccess()).ShouldBeSuccess());
        var owner = Trainer();
        var suspended = await ATrainingAsync(owner);
        owner.Suspend(SuspensionReason.Create("Repeated breaches.").ShouldBeSuccess()).ShouldBeSuccess();
        await _context.SaveChangesAsync();

        var query = new TrainingTitleQuery(_context);
        var visibility = await query.FindVisibilityAsync(
            [offered.Id.Value, withdrawn.Id.Value, withheld.Id.Value, suspended.Id.Value, Guid.NewGuid()]);

        visibility.Should().HaveCount(4);
        visibility[offered.Id.Value].OnOffer.Should().BeTrue();
        visibility[withdrawn.Id.Value].OnOffer.Should().BeFalse();
        visibility[withdrawn.Id.Value].Withheld.Should().BeFalse();
        visibility[withheld.Id.Value].Withheld.Should().BeTrue();
        visibility[withheld.Id.Value].OnOffer.Should().BeFalse();
        visibility[suspended.Id.Value].OnOffer.Should().BeFalse();
        visibility[suspended.Id.Value].Withheld.Should().BeFalse();
        (await query.FindVisibilityAsync([])).Should().BeEmpty();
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

    private Task<bool> IsOnOfferAsync(Guid trainingId) => new TrainingOfferQuery(_context).IsOnOfferAsync(trainingId);

    private static Trainer Trainer() =>
        new TrainerBuilder()
            .WithFirstname("Ada")
            .WithLastname("Lovelace")
            .WithContactEmail("ada.lovelace@example.com")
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
