using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What a stranger reaches through the catalog's doors, and what the database holds for it.
/// </summary>
public sealed class CatalogDoorRules
{
    /// <summary>
    /// Every message to a trainer, is admitted by the catalog's one rule before it is recorded.
    /// </summary>
    /// <remarks>
    /// A visitor's message is the one write of the public catalog, and both stacks record it. Each
    /// file that builds the fact must also ask <c>TrainerContact.AdmitAsync</c>, which holds the
    /// message to a trainer on offer, a training of theirs and an address the domain accepts; a
    /// third door that built the fact without it would carry a message nobody admitted (ADR 0153).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0153",
        "a visitor writes only to a trainer the catalog offers, about a training that trainer offers, " +
        "from an address the domain accepts, and the trainer surface serves a trainer their own portrait alone")]
    public void EveryMessageToATrainer_IsAdmittedByTheCatalogsOneRule() =>
        SourceTree.SourceFiles
            .Where(file => SourceTree.Relative(file).StartsWith("src/", StringComparison.Ordinal))
            .Where(file => SourceTree.ReadText(file).Contains("new TrainerContactedIntegrationEvent(", StringComparison.Ordinal))
            .Selected("source file that records a visitor's message")
            .Where(file => !SourceTree.ReadText(file).Contains("TrainerContact.AdmitAsync(", StringComparison.Ordinal))
            .Select(file =>
                $"'{SourceTree.Relative(file)}' records a visitor's message without asking " +
                "TrainerContact.AdmitAsync, which holds it to a trainer on offer, a training of theirs and " +
                "an address the domain accepts (ADR 0153)")
            .ShouldHold();

    /// <summary>
    /// The title of a training, is compared case-insensitively by the database itself.
    /// </summary>
    /// <remarks>
    /// Read off the model EF Core builds for SQL Server, which is what the migrations are generated
    /// from: a collation removed from the model would leave the next migration to drop it, and the
    /// unique index to hold whatever the server's default happens to be (ADR 0154).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0154",
        "the database compares a training's title as the model does, without regard to case, under a collation the model declares")]
    public void TheTitleOfATraining_IsComparedWithoutRegardToCase_ByTheDatabase()
    {
        using var context = new TrainingContext(new DbContextOptionsBuilder<TrainingContext>()
            .UseSqlServer("Server=unused;Database=unused")
            .Options);

        var title = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(Training))!
            .FindComplexProperty(nameof(Training.Title))!
            .ComplexType.FindProperty("Value")!;

        title.GetCollation().Should().Be(
            TrainingContext.TitleCollation,
            "the unique index on a trainer's titles holds the model's rule only under a case-insensitive collation (ADR 0154)");
        TrainingContext.TitleCollation.Should().Contain("_CI_",
            "a collation that told cases apart would let two trainings share a title the model calls one");
    }
}
