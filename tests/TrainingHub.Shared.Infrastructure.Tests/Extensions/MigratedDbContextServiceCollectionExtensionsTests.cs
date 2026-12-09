using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Shared.Infrastructure.Extensions;
using TrainingHub.Shared.Infrastructure.Tests.Outbox;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore;
using TrainingHub.Shared.Infrastructure.ThirdParty.Identity;
using Xunit;

namespace TrainingHub.Shared.Infrastructure.Tests.Extensions;

/// <summary>
/// The registry the start-up migration step and the readiness probes walk.
/// </summary>
/// <remarks>
/// Those two are shared code and name no context, so everything they do rests on three facts about
/// this registration: a context registered through it is in the registry, under the name the logs
/// and the probe print; the registry keeps the order the registrations were made in, which is the
/// order schemas are applied in; and an entry hands back the scoped instance, not one of its own
/// (ADR 0003, ADR 0108).
/// </remarks>
public sealed class MigratedDbContextServiceCollectionExtensionsTests
{
    private static ServiceProvider Build() =>
        new ServiceCollection()
            .AddMigratedDbContext<OutboxOnlyContext>((_, options) => options.UseSqlite("DataSource=:memory:"))
            .AddMigratedDbContext<TrainingIdentityDbContext>((_, options) => options.UseSqlite("DataSource=:memory:"))
            .BuildServiceProvider(validateScopes: true);

    /// <summary>
    /// The registry, lists every context in the order it was registered.
    /// </summary>
    [Fact]
    public async Task TheRegistry_ListsEveryContext_InTheOrderItWasRegistered()
    {
        await using var provider = Build();

        provider.GetServices<MigratedContext>().Select(context => context.Name)
            .Should().Equal(
                [nameof(OutboxOnlyContext), nameof(TrainingIdentityDbContext)],
                "the start-up step applies schemas in this order and the probe reports them in it");
    }

    /// <summary>
    /// An entry, resolves the instance of the scope it is given.
    /// </summary>
    [Fact]
    public async Task AnEntry_ResolvesTheInstanceOfTheScopeItIsGiven()
    {
        await using var provider = Build();
        await using var scope = provider.CreateAsyncScope();

        var entry = provider.GetServices<MigratedContext>().First();

        entry.Resolve(scope.ServiceProvider).Should().BeSameAs(
            scope.ServiceProvider.GetRequiredService<OutboxOnlyContext>(),
            "the step opens one scope per context and the context must live and die with it");
    }

    /// <summary>
    /// The registration, passes the provider to the options.
    /// </summary>
    [Fact]
    public async Task TheRegistration_PassesTheProviderToTheOptions()
    {
        IServiceProvider? seen = null;

        await using var provider = new ServiceCollection()
            .AddMigratedDbContext<OutboxOnlyContext>((services, options) =>
            {
                seen = services;
                options.UseSqlite("DataSource=:memory:");
            })
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        _ = scope.ServiceProvider.GetRequiredService<OutboxOnlyContext>();

        seen.Should().NotBeNull("a context resolves its interceptors from the provider it is configured with");
    }

    /// <summary>
    /// An entry, refuses a missing name and a missing scope.
    /// </summary>
    [Fact]
    public void AnEntry_RefusesAMissingNameAndAMissingScope()
    {
        var withoutAName = () => new MigratedContext(null!, _ => null!);
        var withoutAScope = () => new MigratedContext("Context", _ => null!).Resolve(null!);

        withoutAName.Should().Throw<ArgumentNullException>();
        withoutAScope.Should().Throw<ArgumentNullException>();
    }

    /// <summary>
    /// The registration, refuses a missing configuration.
    /// </summary>
    [Fact]
    public void TheRegistration_RefusesAMissingConfiguration()
    {
        var register = () => new ServiceCollection().AddMigratedDbContext<OutboxOnlyContext>(null!);

        register.Should().Throw<ArgumentNullException>();
    }
}
