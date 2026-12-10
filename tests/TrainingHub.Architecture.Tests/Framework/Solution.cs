using System.Reflection;
using System.Runtime.CompilerServices;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Domain.Results;
using TrainingHub.Shared.Domain.TrainingCatalog.Trainers;
using TrainingHub.Shared.Infrastructure.ThirdParty.EfCore.Outbox;
using TrainingHub.TrainingCatalog.Api.Controllers;
using TrainingHub.TrainingCatalog.Application.Projections;
using TrainingHub.TrainingCatalog.Infrastructure;

// Aliased rather than imported: the two hosts each declare a TrainerController, and the two
// integration suites each declare an ApiFactory. Naming them through an alias keeps both in scope
// without ceremony at the use site, and states which host is meant at the one place it matters.
using AuthHelper = TrainingHub.Api.TestKit.AuthHelper;
// One anchor per unit-test project. They are referenced for a single rule — "nobody inherits this
// class" — which cannot be answered without seeing every project that could inherit one.
using BffSuite = TrainingHub.Blazor.Bff.Tests.RecordingHandler;
using ClientSuite = TrainingHub.Blazor.Client.Tests.Pages.Catalog.CatalogTopicsTests;
using CqrsUnitSuite = TrainingHub.DDDWithCqrs.Tests.Pagination.PaginationTests;
using CatalogApiSuite = TrainingHub.TrainingCatalog.Api.Tests.Contracts.CatalogSearchMappingsTests;
using CatalogDomainSuite = TrainingHub.Shared.Domain.TrainingCatalog.Tests.Trainings.ValueObjects.AcquiredSkillsTests;
using CatalogInfrastructureSuite = TrainingHub.TrainingCatalog.Infrastructure.Tests.Search.SearchTermsTests;
using InfrastructureSuite = TrainingHub.Shared.Infrastructure.Tests.Interceptors.AuditableEntitiesInterceptorTests;
using KernelSuite = TrainingHub.Shared.Domain.Tests.Results.ResultTests;
using LayeredApplicationSuite = TrainingHub.DDD.Application.Tests.Dtos.ProjectionsTests;
using SharedApiSuite = TrainingHub.Shared.Api.Tests.Extensions.OpenApiDocumentGenerationTests;
using CqrsApiFactory = TrainingHub.DDDWithCqrs.Api.IntegrationTests.Fixtures.ApiFactory;
using CqrsCommandDispatcher = TrainingHub.DDDWithCqrs.Infrastructure.ThirdParty.Mediator.MediatorCommandDispatcher;
using CqrsCreateTrainerCommand = TrainingHub.DDDWithCqrs.Application.Features.Trainers.Create.CreateTrainerCommand;
using CqrsTrainerController = TrainingHub.DDDWithCqrs.Api.Controller.TrainerController;
using LayeredApiFactory = TrainingHub.DDD.Api.IntegrationTests.Fixtures.ApiFactory;
using LayeredTrainerController = TrainingHub.DDD.Api.Controller.TrainerController;
using LayeredTrainerService = TrainingHub.DDD.Application.Services.TrainerServices.TrainerApplicationService;

namespace TrainingHub.Architecture.Tests.Framework;

/// <summary>
/// The assemblies the rules read, each resolved through a type that exists in exactly one of them.
/// </summary>
/// <remarks>
/// Resolved by type rather than by <c>Assembly.Load("TrainingHub.Shared.Domain")</c>, so that
/// renaming a project is a compile error here instead of a rule that quietly stops selecting
/// anything and goes on passing.
/// <para>
/// The solution has three kinds of code, and the names below follow them (ADR 0108). What every
/// bounded context could reuse and that names none: the kernel and the three generic layers over
/// it. What one bounded context owns, written once for both application styles: its domain model
/// and the three layers of its module. And what makes each style a style: the two stacks.
/// </para>
/// <para>
/// Both API hosts declare <c>public partial class Program</c> in the global namespace, and this
/// project references both, so the bare name <c>Program</c> is ambiguous here and using it is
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
    /// <summary>The kernel: the base classes a domain model is built on, and no business.</summary>
    /// <remarks>
    /// <c>TrainingHub.Shared.Domain</c> since ADR 0108. The records and rules written before it
    /// say <em>the kernel</em> of a project that also held the CQS contracts, the unit of work and
    /// the general error codes; those are the shared application layer's now, and what kept the
    /// name is what the word always meant — the root of the graph, referencing no project.
    /// </remarks>
    public static readonly Assembly Kernel = typeof(Result).Assembly;

    /// <summary>The application contracts every bounded context shares: the facts and the ports around them.</summary>
    /// <remarks>
    /// Anchored on a type that belongs to the shared layer by decision rather than by accident —
    /// the base of every integration fact — so the name keeps meaning the generic layer wherever a
    /// context's own code goes (ADR 0108).
    /// </remarks>
    public static readonly Assembly SharedApplication = typeof(IntegrationEvent).Assembly;

    /// <summary>The infrastructure every bounded context shares, anchored on the outbox for the same reason.</summary>
    public static readonly Assembly SharedInfrastructure = typeof(OutboxMessage).Assembly;

    /// <summary>The HTTP plumbing every bounded context shares, anchored on the problem funnel.</summary>
    public static readonly Assembly SharedApi = typeof(ProblemResultExtensions).Assembly;

    /// <summary>The three generic layers over the kernel, which reference no bounded context.</summary>
    public static readonly IReadOnlyList<Assembly> GenericLayers = [SharedApplication, SharedInfrastructure, SharedApi];

    /// <summary>Every bounded context's domain model: one assembly per context, shared by both stacks.</summary>
    /// <remarks>
    /// A layer is a set of assemblies, not one. Each set below names a type on every side of the
    /// line between what is generic and what a bounded context owns, and keeps the distinct
    /// assemblies they live in — so a second context adds one anchor to each set and every rule
    /// about the layer reads it, with no rule edited. The alternative — one marker per layer —
    /// re-points silently when its marker moves, and every rule about the layer goes on passing
    /// over half of it (ADR 0108).
    /// </remarks>
    public static readonly IReadOnlyList<Assembly> Domains = Distinct(typeof(Trainer));

    /// <summary>Every application layer both stacks share: the generic one, then each module's.</summary>
    public static readonly IReadOnlyList<Assembly> Applications =
        Distinct(typeof(IntegrationEvent), typeof(TrainerProjections));

    /// <summary>Every infrastructure both stacks share: the generic one, then each module's.</summary>
    public static readonly IReadOnlyList<Assembly> Infrastructures =
        Distinct(typeof(OutboxMessage), typeof(UnitOfWork));

    /// <summary>Every class library of the HTTP boundary both hosts share: the generic one, then each module's.</summary>
    public static readonly IReadOnlyList<Assembly> ApiLibraries =
        Distinct(typeof(ProblemResultExtensions), typeof(CatalogControllerBase));

    /// <summary>What the bounded contexts own between them: each domain model, and each module's three layers.</summary>
    /// <remarks>
    /// Derived rather than listed: everything in the four sets above that is neither the kernel nor
    /// a generic layer. It is what the generic layers are forbidden to reference.
    /// </remarks>
    public static readonly IReadOnlyList<Assembly> BoundedContexts =
    [
        .. Domains,
        .. Applications.Concat(Infrastructures).Concat(ApiLibraries).Except(GenericLayers)
    ];

    public static readonly Assembly LayeredApplication = typeof(LayeredTrainerService).Assembly;

    public static readonly Assembly LayeredApi = typeof(LayeredTrainerController).Assembly;

    public static readonly Assembly CqrsApplication = typeof(CqrsCreateTrainerCommand).Assembly;

    public static readonly Assembly CqrsInfrastructure = typeof(CqrsCommandDispatcher).Assembly;

    public static readonly Assembly CqrsApi = typeof(CqrsTrainerController).Assembly;

    public static readonly Assembly TestKit = typeof(AuthHelper).Assembly;

    public static readonly Assembly LayeredSuite = typeof(LayeredApiFactory).Assembly;

    public static readonly Assembly CqrsSuite = typeof(CqrsApiFactory).Assembly;

    /// <summary>The two API hosts, for every rule asserting they publish the same thing.</summary>
    public static readonly IReadOnlyList<Assembly> Hosts = [LayeredApi, CqrsApi];

    /// <summary>The two integration suites, for the rule that the shared kit is run by both.</summary>
    public static readonly IReadOnlyList<Assembly> Suites = [LayeredSuite, CqrsSuite];

    /// <summary>The code of the two stacks: what makes each application style a style.</summary>
    public static readonly IReadOnlyList<Assembly> Stacks =
    [
        LayeredApplication, LayeredApi,
        CqrsApplication, CqrsInfrastructure, CqrsApi
    ];

    /// <summary>Every backend assembly under inspection.</summary>
    public static readonly IReadOnlyList<Assembly> Backend =
    [
        Kernel, .. Domains, .. Applications, .. Infrastructures, .. ApiLibraries,
        .. Stacks
    ];

    /// <summary>
    /// Everything: the product, every test project, and this suite itself.
    /// </summary>
    /// <remarks>
    /// For the rules whose statement is about all of it at once. "Nobody inherits this class" cannot
    /// be said from a partial view — a production class whose only subclass is a test double is
    /// inherited, and sealing it would not compile — so the rule that says it has to see every test
    /// project too. That is what the ten unit-test references in this csproj are for; nothing else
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
        typeof(KernelSuite).Assembly,
        typeof(CatalogDomainSuite).Assembly,
        typeof(LayeredApplicationSuite).Assembly,
        typeof(CqrsUnitSuite).Assembly,
        typeof(SharedApiSuite).Assembly,
        typeof(InfrastructureSuite).Assembly,
        typeof(CatalogApiSuite).Assembly,
        typeof(CatalogInfrastructureSuite).Assembly,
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
    public static IEnumerable<Type> DeclaredTypes(this IEnumerable<Assembly> assemblies) =>
        assemblies.SelectMany(assembly => assembly.DeclaredTypes());

    /// <summary>The distinct assemblies the given anchors live in, in the order given.</summary>
    private static Assembly[] Distinct(params Type[] anchors) =>
        [.. anchors.Select(anchor => anchor.Assembly).Distinct()];

    /// <summary>
    /// The types a rule should look at in one assembly: everything a human wrote.
    /// </summary>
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
