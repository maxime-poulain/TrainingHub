using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainingAggregate.ValueObjects;
using TrainingHub.Shared.Catalog.Infrastructure.Development;
using TrainingHub.Shared.Catalog.Infrastructure.Extensions;
using Xunit;
using TrainingHub.Shared.Api.Extensions;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What keeps five hundred invented trainings out of anywhere but a development database
/// (ADR 0079, ADR 0229).
/// </summary>
/// <remarks>
/// The seeder is the most destructive thing in this repository that nobody would call destructive.
/// It creates a hundred and sixty accounts with a password committed in plain sight, sends as
/// many emails, and fills a catalog — all of which is exactly right on a developer's machine and
/// none of which has any business happening anywhere else. Three gates say so, and a gate that
/// quietly stops being named is a gate that stops existing.
/// </remarks>
public sealed class DevelopmentDataRules
{
    /// <summary>
    /// The one place the gates are written.
    /// </summary>
    private const string TheSeeder =
        "src/Shared/Catalog/TrainingHub.Shared.Catalog.Infrastructure/Extensions/DevelopmentSeedExtensions.cs";

    /// <summary>
    /// The questions asked before anything is written, in the seeder's own words.
    /// </summary>
    /// <remarks>
    /// The configuration key is named as the literal rather than as the constant, because the
    /// constant is what a rename would carry along and the literal is what a developer actually
    /// sets. A key renamed on one side and not the other is a gate that answers a question nobody
    /// asks any more, and it fails open.
    /// </remarks>
    private static readonly string[] TheGates =
    [
        "OpenApiDocumentGeneration.IsInProgress()",
        "IsDevelopment()",
        "\"DevelopmentData:Enabled\"",
        "CountAsync("
    ];

    /// <summary>
    /// The development dataset, only opens in development over a small database.
    /// </summary>
    /// <remarks>
    /// Read from the source rather than exercised, and deliberately so: proving the behavior would
    /// mean standing up a host per gate against a database, and what can actually be lost here is a
    /// line somebody deleted while making the seeder do one more thing. The gates are distinct
    /// questions and each is checked on its own, so removing one is one failure rather than a
    /// general complaint.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0079",
        "the development catalog is created in Development, and never otherwise")]
    [ArchitectureRule("0229",
        "a development host seeds the catalog whenever its database holds fewer than five hundred trainings, and no committed configuration names the seeding")]
    public void TheDevelopmentDataset_OnlyOpensInDevelopment()
    {
        var seeder = SourceTree.ReadText(Path.Combine(
            SourceTree.RepositoryRoot, TheSeeder.Replace('/', Path.DirectorySeparatorChar)));

        TheGates
            .Selected("gate the seeder asks before writing anything")
            .Where(gate => !seeder.Contains(gate, StringComparison.Ordinal))
            .Select(gate =>
                $"'{TheSeeder}' no longer names {gate}. Each gate refuses a different way of reaching " +
                "this code — a client generation, a deployment, a developer who turned it off and a " +
                "database that is already full — and a missing one fails open (ADR 0079, ADR 0229)")
            .ShouldHold();
    }

    /// <summary>
    /// No committed configuration, names the development catalog.
    /// </summary>
    /// <remarks>
    /// The seeding starts by itself, so a committed section would only be a second place to switch it
    /// off for everybody who clones the repository. A developer's own
    /// <c>appsettings.Local.json</c> is git-ignored and stays theirs to write.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0229",
        "a development host seeds the catalog whenever its database holds fewer than five hundred trainings, and no committed configuration names the seeding")]
    public void NoCommittedConfiguration_NamesTheDevelopmentCatalog() =>
        SourceTree.AllFiles
            .Select(SourceTree.Relative)
            .Where(IsCommittedSettings)
            .Selected("appsettings file the repository ships")
            .Where(NamesTheDevelopmentCatalog)
            .Select(file =>
                $"'{file}' configures the development catalog. The seeding starts by itself in " +
                "Development, and a developer who turns it off does so in appsettings.Local.json " +
                "or the shell (ADR 0229)")
            .ShouldHold();

    private static bool IsCommittedSettings(string file)
    {
        var name = Path.GetFileName(file);

        return name.StartsWith("appsettings", StringComparison.Ordinal)
            && name.EndsWith(".json", StringComparison.Ordinal)
            && name != "appsettings.Local.json";
    }

    private static bool NamesTheDevelopmentCatalog(string file)
    {
        using var document = JsonDocument.Parse(
            SourceTree.ReadText(Path.Combine(SourceTree.RepositoryRoot, file)),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

        return document.RootElement.EnumerateObject()
            .Any(property => property.Name.StartsWith("DevelopmentData", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The seeded catalog, stays under the domain's own quota.
    /// </summary>
    /// <remarks>
    /// Both numbers are read rather than restated, so this fails whichever of the two moves. What it
    /// defends is not the seeding but what happens afterwards: a seeded trainer sitting on
    /// <c>Training.MaximumPerTrainer</c> would meet a refusal on the first training anybody created
    /// by hand, and that refusal — correct, and produced by the fixture rather than by the user —
    /// reads as a defect in the product.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0079",
        "a seeded trainer can still create a training by hand, so the seeded catalog stays under the quota")]
    public void TheSeededCatalog_StaysUnderTheDomainsOwnQuota()
    {
        new[]
        {
            (Seeded: DevelopmentDataset.MaximumTrainingsPerTrainer, Admitted: Training.MaximumPerTrainer)
        }
            .Selected("bound the seeded catalog is held to")
            .Where(bounds => bounds.Seeded >= bounds.Admitted)
            .Select(bounds =>
                $"the dataset gives a trainer up to {bounds.Seeded} trainings and the domain admits " +
                $"{bounds.Admitted}. A seeded catalog on the quota refuses the first training created " +
                "by hand, which is the rule working and looks like the product failing (ADR 0079)")
            .ShouldHold();
    }

    /// <summary>
    /// Every seeded training, suggests a price the domain accepts.
    /// </summary>
    /// <remarks>
    /// Both ends are read: the placed dataset, which must draw a price the value object admits, and
    /// the compiled seeder, which must build it. Without the second a seeder handing the aggregate
    /// no price would satisfy the first.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0219",
        "every training of the development catalog suggests a price, drawn at random from a constant seed of its own")]
    public void EverySeededTraining_SuggestsAPriceTheDomainAccepts()
    {
        var refused = DevelopmentDataset
            .Build(DevelopmentSeedExtensions.TargetTrainings, new DateTime(2026, 8, 14, 0, 0, 0, DateTimeKind.Utc))
            .SelectMany(trainer => trainer.Trainings)
            .Selected("training the development catalog places")
            .Where(training => IndicativePrice
                .Create(training.IndicativeAmountExcludingVat, training.IndicativeVatRate)
                .Match(_ => false, _ => true))
            .Select(training =>
                $"'{training.Title}' is placed with {training.IndicativeAmountExcludingVat} euros at " +
                $"{training.IndicativeVatRate} percent, a price the domain refuses, so the seeder would stop " +
                "on it (ADR 0219)");

        var seederBuildsIt = CompiledCalls
            .To(Solution.Backend, nameof(IndicativePrice), nameof(IndicativePrice.Create))
            .Any(caller => caller.Owner == typeof(DevelopmentSeedExtensions).FullName);

        refused
            .Concat(seederBuildsIt
                ? []
                :
                [
                    $"'{TheSeeder}' no longer builds an {nameof(IndicativePrice)}, so the seeded trainings " +
                    "suggest no price (ADR 0219)"
                ])
            .ShouldHold();
    }

    /// <summary>
    /// The seeded password, satisfies the production policy.
    /// </summary>
    /// <remarks>
    /// The claim ADR 0079 makes about the word the seeder ships: it passes as written, and nothing
    /// about Identity was relaxed to let it. Both halves are executable here — the options come from
    /// the real <c>AddApiIdentity</c>, and the verdict comes from the framework's own
    /// <see cref="PasswordValidator{TUser}"/> rather than from a second reading of the same six
    /// flags. Tighten the posture and this fails, which is the right way round: the fixture is what
    /// has to move.
    /// <para>
    /// The user store is a stub that answers nothing, and that is sound rather than lazy — the
    /// validator reads the manager's options and its error describer and touches no store at all.
    /// Standing up Identity's EF store here would put a database behind a question that has none.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0079",
        "the seeded password passes the production policy as written, and nothing was relaxed to let it")]
    public async Task TheSeededPassword_SatisfiesTheProductionPolicy()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApiIdentity(new ConfigurationBuilder().Build());

        await using var provider = services.BuildServiceProvider();

        using var manager = new UserManager<IdentityUser<Guid>>(
            new UnusedUserStore(),
            provider.GetRequiredService<IOptions<IdentityOptions>>(),
            new PasswordHasher<IdentityUser<Guid>>(),
            [],
            [],
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            provider,
            NullLogger<UserManager<IdentityUser<Guid>>>.Instance);

        var verdict = await new PasswordValidator<IdentityUser<Guid>>()
            .ValidateAsync(manager, new IdentityUser<Guid>(), DevelopmentSeedExtensions.SeededPassword);

        verdict.Errors
            .Select(error =>
                "the configured password policy refuses DevelopmentSeedExtensions.SeededPassword: " +
                $"{error.Description} Either the seeder names a word this product would never accept, " +
                "or the posture was tightened and the fixture was not moved with it (ADR 0079)")
            .ShouldHold();
    }

    /// <summary>
    /// A store the validator never reaches, present because the manager's constructor demands one.
    /// </summary>
    private sealed class UnusedUserStore : IUserStore<IdentityUser<Guid>>
    {
        public void Dispose()
        {
        }

        public Task<string> GetUserIdAsync(IdentityUser<Guid> user, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<string?> GetUserNameAsync(IdentityUser<Guid> user, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task SetUserNameAsync(IdentityUser<Guid> user, string? userName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<string?> GetNormalizedUserNameAsync(IdentityUser<Guid> user, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task SetNormalizedUserNameAsync(
            IdentityUser<Guid> user, string? normalizedName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IdentityResult> CreateAsync(IdentityUser<Guid> user, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IdentityResult> UpdateAsync(IdentityUser<Guid> user, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IdentityResult> DeleteAsync(IdentityUser<Guid> user, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IdentityUser<Guid>?> FindByIdAsync(string userId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IdentityUser<Guid>?> FindByNameAsync(
            string normalizedUserName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
