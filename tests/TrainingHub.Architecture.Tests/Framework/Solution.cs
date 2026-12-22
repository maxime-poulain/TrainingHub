using System.Reflection;
using System.Runtime.CompilerServices;
using TrainingHub.Shared.Catalog.Api.Controllers;
using TrainingHub.Shared.Catalog.Application.Projections;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Catalog.Domain.Aggregates.TrainerAggregate;
using TrainingHub.Shared.Catalog.Infrastructure;
using TrainingHub.Shared.Scheduling.Api.Contracts.Mappings;
using TrainingHub.Shared.Scheduling.Application.Projections;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure;

// Aliased rather than imported: the two hosts each declare a TrainerController, and the two
// integration suites each declare an ApiFactory. Naming them through an alias keeps both in scope
// without ceremony at the use site, and states which host is meant at the one place it matters.
using AuthHelper = TrainingHub.Shared.Catalog.Api.TestKit.AuthHelper;
// One anchor per unit-test project. They are referenced for a single rule — "nobody inherits this
// class" — which cannot be answered without seeing every project that could inherit one.
using BffSuite = TrainingHub.Blazor.Bff.Tests.RecordingHandler;
using ClientSuite = TrainingHub.Blazor.Client.Tests.Pages.Catalog.CatalogTopicsTests;
using CqrsUnitSuite = TrainingHub.DDDWithCqrs.Catalog.Tests.Pagination.PaginationTests;
using DomainSuite = TrainingHub.Shared.Catalog.Domain.Tests.Aggregates.TrainingAggregate.ValueObjects.AcquiredSkillsTests;
using SchedulingDomainSuite = TrainingHub.Shared.Scheduling.Domain.Tests.Aggregates.TrainingSessionAggregate.TrainingSessionDraftTests;
using CatalogApiSuite = TrainingHub.Shared.Catalog.Api.Tests.Contracts.CatalogSearchMappingsTests;
using SchedulingApiSuite = TrainingHub.Shared.Scheduling.Api.Tests.Http.CommitmentCalendarFileTests;
using CatalogInfrastructureSuite = TrainingHub.Shared.Catalog.Infrastructure.Tests.Search.SearchTermsTests;
using SchedulingInfrastructureSuite = TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories.TrainingSessionRepositoryTests;
using SchedulingIntegrationSuite = TrainingHub.Shared.Scheduling.Infrastructure.IntegrationTests.Persistence.SchedulingPersistenceTests;
using SharedApplicationSuite = TrainingHub.Shared.Application.Tests.IntegrationEventHandlers.SendErasureNoticeWhenAccountErasedIntegrationEventHandlerTests;
using SharedInfrastructureSuite = TrainingHub.Shared.Infrastructure.Tests.Interceptors.AuditableEntitiesInterceptorTests;
using LayeredApplicationSuite = TrainingHub.DDD.Catalog.Application.Tests.Dtos.ProjectionsTests;
using SharedApiSuite = TrainingHub.Shared.Api.Tests.Extensions.OpenApiDocumentGenerationTests;
using CqrsApiFactory = TrainingHub.DDDWithCqrs.Catalog.Api.IntegrationTests.Fixtures.ApiFactory;
using CqrsCommandDispatcher = TrainingHub.DDDWithCqrs.Catalog.Infrastructure.ThirdParty.Mediator.MediatorCommandDispatcher;
using CqrsCreateTrainerCommand = TrainingHub.DDDWithCqrs.Catalog.Application.Features.Trainers.Create.CreateTrainerCommand;
using CqrsTrainerController = TrainingHub.DDDWithCqrs.Catalog.Api.Controller.TrainerController;
using LayeredApiFactory = TrainingHub.DDD.Catalog.Api.IntegrationTests.Fixtures.ApiFactory;
using LayeredTrainerController = TrainingHub.DDD.Catalog.Api.Controller.TrainerController;
using LayeredTrainerService = TrainingHub.DDD.Catalog.Application.Services.TrainerServices.TrainerApplicationService;
using LayeredSessionController = TrainingHub.DDD.Scheduling.Api.Controller.TrainingSessionController;
using LayeredSessionService = TrainingHub.DDD.Scheduling.Application.Services.TrainingSessionServices.TrainingSessionApplicationService;
using CqrsSessionController = TrainingHub.DDDWithCqrs.Scheduling.Api.Controller.TrainingSessionController;
using CqrsCreateSessionCommand = TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.Create.CreateTrainingSessionCommand;
using CqrsSessionQueryHandler = TrainingHub.DDDWithCqrs.Scheduling.Infrastructure.Features.TrainingSessions.GetById.GetTrainingSessionByIdQueryHandler;
using LayeredSchedulingSuite = TrainingHub.DDD.Scheduling.Application.Tests.Services.TrainingSessionServices.TrainingSessionApplicationServiceTests;
using CqrsSchedulingSuite = TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers.PlanTrainingOccurrenceCommandHandlerTests;
using TrainingHub.Shared.Api.Controllers;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Infrastructure.Outbox;

namespace TrainingHub.Architecture.Tests.Framework;

/// <summary>
/// The assemblies the rules read, each resolved through a type that exists in exactly one of them.
/// </summary>
/// <remarks>
/// Resolved by type rather than by <c>Assembly.Load("TrainingHub.Shared.Catalog.Domain")</c>, so that
/// renaming a project is a compile error here instead of a rule that quietly stops selecting
/// anything and goes on passing.
/// <para>
/// Both hosts declare <c>public partial class Program</c> in the global namespace, and this
/// project reaches both through the integration suites, so the bare name <c>Program</c> is ambiguous here and using it is
/// CS0433. Nothing in this suite needs it. The alternative, <c>extern alias</c>, is a
/// whole-assembly instrument for a one-identifier problem: it would take every other type of that
/// host out of the global scope too.
/// </para>
/// <para>
/// The three routing projects have no entry. They hold no source file, so there is no type to name
/// them by — their edges are checked from the csproj graph, which needs no assembly at all.
/// </para>
/// </remarks>
internal static class Solution
{
    public static readonly Assembly Kernel = typeof(Result).Assembly;

    public static readonly Assembly Domain = typeof(Trainer).Assembly;

    public static readonly Assembly SchedulingDomain = typeof(TrainingSession).Assembly;

    /// <summary>
    /// The domain of every bounded context. A rule about how a domain is modeled reads all of
    /// them; a rule about the catalog's own vocabulary names <see cref="Domain"/>.
    /// </summary>
    public static readonly IReadOnlyList<Assembly> Domains = [Domain, SchedulingDomain];

    // Each of the three shared layers is one assembly for what no bounded context owns
    // (ADR 0109) and one per bounded context. A rule about a layer reads them all, through the
    // sets below; a rule about one of them names it.
    public static readonly Assembly SharedApplication = typeof(IntegrationEvent).Assembly;

    public static readonly Assembly CatalogApplication = typeof(TrainerProjections).Assembly;

    public static readonly Assembly SchedulingApplication = typeof(TrainingSessionProjections).Assembly;

    public static readonly Assembly SharedInfrastructure = typeof(OutboxSession).Assembly;

    public static readonly Assembly CatalogInfrastructure = typeof(UnitOfWork).Assembly;

    public static readonly Assembly SchedulingInfrastructure = typeof(SchedulingUnitOfWork).Assembly;

    public static readonly Assembly SharedApi = typeof(ApiControllerBase).Assembly;

    public static readonly Assembly CatalogApi = typeof(CatalogControllerBase).Assembly;

    public static readonly Assembly SchedulingApi = typeof(SchedulingToHttpMappings).Assembly;

    /// <summary>The application layer both stacks share: the generic part and each context's.</summary>
    public static readonly IReadOnlyList<Assembly> Applications =
        [SharedApplication, CatalogApplication, SchedulingApplication];

    /// <summary>The infrastructure both stacks share: the generic part and each context's.</summary>
    public static readonly IReadOnlyList<Assembly> Infrastructures =
        [SharedInfrastructure, CatalogInfrastructure, SchedulingInfrastructure];

    /// <summary>The API libraries both hosts build on: the generic one and each context's.</summary>
    public static readonly IReadOnlyList<Assembly> ApiLibraries = [SharedApi, CatalogApi, SchedulingApi];

    // What each stack writes of its own is one assembly per layer and per bounded context, so a
    // rule about a stack's layer reads a set: a second context joined it by being added below,
    // and no rule had to hear of it.

    /// <summary>The layered stack's application services, one assembly per bounded context.</summary>
    public static readonly IReadOnlyList<Assembly> LayeredApplications =
        [typeof(LayeredTrainerService).Assembly, typeof(LayeredSessionService).Assembly];

    /// <summary>The layered stack's controllers, one assembly per bounded context.</summary>
    public static readonly IReadOnlyList<Assembly> LayeredApis =
        [typeof(LayeredTrainerController).Assembly, typeof(LayeredSessionController).Assembly];

    /// <summary>The CQRS stack's commands, queries and command handlers, one assembly per bounded context.</summary>
    public static readonly IReadOnlyList<Assembly> CqrsApplications =
        [typeof(CqrsCreateTrainerCommand).Assembly, typeof(CqrsCreateSessionCommand).Assembly];

    /// <summary>The CQRS stack's query handlers, one assembly per bounded context.</summary>
    public static readonly IReadOnlyList<Assembly> CqrsInfrastructures =
        [typeof(CqrsCommandDispatcher).Assembly, typeof(CqrsSessionQueryHandler).Assembly];

    /// <summary>The CQRS stack's controllers, one assembly per bounded context.</summary>
    public static readonly IReadOnlyList<Assembly> CqrsApis =
        [typeof(CqrsTrainerController).Assembly, typeof(CqrsSessionController).Assembly];

    public static readonly Assembly TestKit = typeof(AuthHelper).Assembly;

    public static readonly Assembly LayeredSuite = typeof(LayeredApiFactory).Assembly;

    public static readonly Assembly CqrsSuite = typeof(CqrsApiFactory).Assembly;

    /// <summary>
    /// The API libraries the two hosts serve their bounded contexts from, for every rule about
    /// what a host publishes. They were the hosts themselves until ADR 0110 gave each stack a
    /// host of its own; the controllers, and so everything these rules read, stayed here. A rule
    /// that compares one stack with the other reads <see cref="LayeredApis"/> and
    /// <see cref="CqrsApis"/> instead.
    /// </summary>
    public static readonly IReadOnlyList<Assembly> Hosts = [.. LayeredApis, .. CqrsApis];

    /// <summary>The two integration suites, for the rule that the shared kit is run by both.</summary>
    public static readonly IReadOnlyList<Assembly> Suites = [LayeredSuite, CqrsSuite];

    /// <summary>Every backend assembly under inspection.</summary>
    public static readonly IReadOnlyList<Assembly> Backend =
    [
        Kernel, .. Domains, .. Applications, .. Infrastructures, .. ApiLibraries,
        .. LayeredApplications, .. LayeredApis,
        .. CqrsApplications, .. CqrsInfrastructures, .. CqrsApis
    ];

    /// <summary>
    /// Everything: the product, every test project, and this suite itself.
    /// </summary>
    /// <remarks>
    /// For the rules whose statement is about all of it at once. "Nobody inherits this class" cannot
    /// be said from a partial view — a production class whose only subclass is a test double is
    /// inherited, and sealing it would not compile — so the rule that says it has to see every test
    /// project too. That is what the seven unit-test references in this csproj are for; nothing else
    /// uses them.
    /// <para>
    /// Whole since ADR 0076. The bUnit suite was the one absentee, kept out by a package override
    /// that a second target framework required and that one framework ended — two classes this
    /// list could not see came into view with it.
    /// </para>
    /// </remarks>
    public static readonly IReadOnlyList<Assembly> All =
    [
        .. Backend,
        TestKit, LayeredSuite, CqrsSuite,
        typeof(DomainSuite).Assembly,
        typeof(SchedulingDomainSuite).Assembly,
        typeof(LayeredApplicationSuite).Assembly,
        typeof(CqrsUnitSuite).Assembly,
        typeof(SharedApplicationSuite).Assembly,
        typeof(SharedInfrastructureSuite).Assembly,
        typeof(SharedApiSuite).Assembly,
        typeof(CatalogInfrastructureSuite).Assembly,
        typeof(SchedulingInfrastructureSuite).Assembly,
        typeof(LayeredSchedulingSuite).Assembly,
        typeof(CqrsSchedulingSuite).Assembly,
        typeof(SchedulingIntegrationSuite).Assembly,
        typeof(CatalogApiSuite).Assembly,
        typeof(SchedulingApiSuite).Assembly,
        typeof(BffSuite).Assembly,
        typeof(ClientSuite).Assembly,
        typeof(Solution).Assembly
    ];

    /// <summary>
    /// The types a rule should look at: everything a human wrote.
    /// </summary>
    /// <remarks>
    /// Compiler-generated types are skipped — closures, iterator state machines, record
    /// scaffolding, and whatever a source generator left behind. None of them is anybody's
    /// decision, and a rule about sealedness or constructors would fail on them for a reason no
    /// reader could act on.
    /// <para>
    /// So is the code the build writes, and it needs saying separately.
    /// <see cref="SourceTree.IsGenerated"/> already excludes it from every rule that reads files,
    /// deriving that from the <c>&lt;auto-generated&gt;</c> header or the <c>.editorconfig</c>
    /// section that declares it generated. Reflection has no such header to read: a scaffolded class
    /// looks exactly like a hand-written one, and the sealing rule found two and was right to.
    /// </para>
    /// </remarks>
    /// <summary>The types a rule should look at, across the assemblies that make one layer.</summary>
    public static IEnumerable<Type> DeclaredTypes(this IEnumerable<Assembly> assemblies) =>
        assemblies.SelectMany(assembly => assembly.DeclaredTypes());

    public static IEnumerable<Type> DeclaredTypes(this Assembly assembly) =>
        assembly.GetTypes().Where(type =>
            !type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false)
            && !type.Name.Contains('<', StringComparison.Ordinal)
            && !IsToolWritten(type));

    /// <summary>Whether a tool wrote this type, rather than a person.</summary>
    /// <remarks>
    /// EF marks its own output, and the marking is matched by the attribute's full name rather than
    /// by the type, so that stating this does not oblige the architecture project to reference EF
    /// Core for the sake of two strings. A migration and a model snapshot both carry
    /// <c>[DbContext]</c>; a migration carries <c>[Migration]</c> as well.
    /// <para>
    /// The test SDK's entry point is matched by name, because that is what it offers. Every test
    /// project gets an <c>AutoGeneratedProgram</c> in the global namespace, written into <c>obj/</c>
    /// by <c>Microsoft.NET.Test.Sdk</c> and compiled in — a class no repository convention can reach,
    /// since there is no file in the tree to change.
    /// </para>
    /// </remarks>
    private static bool IsToolWritten(Type type) =>
        type.FullName is "AutoGeneratedProgram"
        || type.GetCustomAttributesData().Any(attribute =>
            attribute.AttributeType.FullName is
                "Microsoft.EntityFrameworkCore.Infrastructure.DbContextAttribute"
                or "Microsoft.EntityFrameworkCore.Migrations.MigrationAttribute");
}
