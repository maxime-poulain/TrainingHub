using System.Reflection;
using NetArchTest.Rules;
using TrainingHub.Architecture.Tests.Framework;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What the innermost layers are allowed to know about.
/// </summary>
/// <remarks>
/// The dependency rule is the one architectural claim this repository makes on every page, and the
/// one nothing checked. It is also the claim that decays invisibly: a <c>using</c> added to fix
/// something at four in the afternoon does not look like an architectural decision, and by the time
/// it is one, the reason it was added has been forgotten.
/// </remarks>
public sealed class KernelPurityRules
{
    /// <summary>The namespaces the inner layers are defined by not knowing.</summary>
    private static readonly string[] TheOutsideWorld =
    [
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "Microsoft.Extensions.DependencyInjection"
    ];

    /// <summary>
    /// The domain, knows neither persistence nor http.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "the domain knows nothing of persistence, HTTP, or the shape of the messages the API receives")]
    public void TheDomain_KnowsNeitherPersistenceNorHttp()
    {
        // The kernel with every context's model, one assembly at a time: the base classes are part
        // of what a domain is made of, and a failure names the assembly that broke the rule.
        foreach (var layer in (Assembly[])[Solution.Kernel, .. Solution.Domains])
        {
            Types.InAssembly(layer)
                .Should()
                .NotHaveDependencyOnAny(TheOutsideWorld)
                .GetResult()
                .ShouldHold();
        }
    }

    /// <summary>
    /// The domain, does not know the messaging library.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "the domain knows nothing of the messaging library either — that trade stops at the kernel")]
    public void TheDomain_DoesNotKnowTheMessagingLibrary() =>
        // Written against directly-declared interfaces, and that is the whole difficulty. A
        // NetArchTest rule reads this the other way and fails on every domain event: they
        // implement IDomainEvent, the kernel declares IDomainEvent as an INotification, and a
        // dependency search resolves that. The transitive reading is not wrong — the domain does
        // reach Mediator through the kernel — it is simply not the decision. ADR 0012 accepts the
        // coupling at the kernel; what must never happen is a domain type reaching for the library
        // on its own, and only the declared interfaces can tell the two apart.
        Solution.Domains.DeclaredTypes()
            .Selected("type in the domain")
            .Where(type => DeclaredInterfaces(type)
                .Any(contract => contract.Namespace?.StartsWith("Mediator", StringComparison.Ordinal) == true))
            .Select(type =>
                $"{type.FullName} implements a Mediator interface itself. Inheriting the kernel's " +
                "IDomainEvent is the recorded trade; naming the library here is a new one")
            .ShouldHold();

    /// <summary>The interfaces a type lists in its own declaration.</summary>
    /// <remarks>
    /// Reflection only offers the closure — every interface, including those reached through a base
    /// type or through another interface. Subtracting what the base type and the interfaces
    /// themselves bring leaves what the declaration actually said.
    /// </remarks>
    private static IEnumerable<Type> DeclaredInterfaces(Type type)
    {
        var all = type.GetInterfaces();

        var inherited = all
            .SelectMany(contract => contract.GetInterfaces())
            .Concat(type.BaseType?.GetInterfaces() ?? Type.EmptyTypes);

        return all.Except(inherited);
    }

    /// <summary>
    /// The packages a domain project may reference, each with the reason it was admitted.
    /// </summary>
    /// <remarks>
    /// A permission rather than a refusal, for the reason
    /// <c>NoGenericSharedProject_ReferencesABoundedContext</c> gives. A list of what a domain must
    /// not know — an ORM, a web framework, a message bus, a data-access library — has to be told
    /// about every library that will ever exist, and the one it has not heard of is the one that
    /// arrives. Two entries, and a third is a decision that needs a record.
    /// </remarks>
    private static readonly IReadOnlyDictionary<string, string> PackagesTheDomainMayReference =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Mediator.Abstractions"] =
                "it backs IDomainEvent, the one messaging contract left in the kernel (ADR 0012, ADR 0108)",
            ["EmailValidation"] =
                "the syntax check the Email value object delegates to: a pure function over a string",
        };

    /// <summary>
    /// The domain, references no package but the recorded ones.
    /// </summary>
    /// <remarks>
    /// The rules above read what the domain's types depend on; this one reads what its projects
    /// ask for, which is where a dependency arrives before any type uses it. The compiler prunes a
    /// reference nothing names yet, so a package added to a domain project is invisible to a
    /// dependency search until the day it is used — and it is by then in the graph of every
    /// project above, both stacks included, since the model is the one assembly they share
    /// (ADR 0108).
    /// <para>
    /// Both directions are closed: an entry no domain project references anymore is a permission
    /// left standing for whoever needs one next.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0108",
        "the domain is independent of every framework: the kernel and each context's model " +
        "reference the packages recorded for them and no other")]
    public void TheDomain_ReferencesNoPackageButTheRecordedOnes()
    {
        var referenced = ((Assembly[])[Solution.Kernel, .. Solution.Domains])
            .Select(assembly => ProjectGraph.Project(assembly.GetName().Name!))
            .Selected("domain project")
            .SelectMany(project => project.PackageReferences
                .Select(package => (Project: project.Name, Package: package.Name)))
            .ToArray();

        referenced
            .Where(reference => !PackagesTheDomainMayReference.ContainsKey(reference.Package))
            .Select(reference =>
                $"{reference.Project} references the package '{reference.Package}', which no record " +
                "admits into the domain. The model is what both application styles share, so what " +
                "it references, every project above it carries: persistence, HTTP, messaging and " +
                "data access belong to the layers outside. If the package is a decision, record it " +
                "and add it to KernelPurityRules.PackagesTheDomainMayReference with its reason")
            .Concat(PackagesTheDomainMayReference
                .Where(recorded => !referenced.Any(reference =>
                    reference.Package.Equals(recorded.Key, StringComparison.Ordinal)))
                .Select(recorded =>
                    $"'{recorded.Key}' is recorded as a package the domain may reference " +
                    $"({recorded.Value}), and no domain project references it anymore. Remove the " +
                    "entry: a permission nobody uses is the next one's excuse"))
            .ShouldHold();
    }

    /// <summary>
    /// Only the eight recorded contracts, inherit the messaging library.
    /// </summary>
    /// <remarks>
    /// ADR 0012 recorded the eight and kept them together in the kernel. ADR 0108 divided the
    /// kernel and they went two ways: <c>IDomainEvent</c> stayed with the base classes, because
    /// every event of every context implements it, and the seven others — the handler contract and
    /// the six CQS contracts — joined the shared application layer, which is where a handler and a
    /// command belong. The list is held per home, so a contract moved back into the domain fails
    /// here as surely as a ninth one would.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0012",
        "the kernel knows Mediator, and that is a recorded trade covering exactly eight types")]
    [ArchitectureRule("0108",
        "the Mediator trade narrows to one type in the domain: the seven other recorded types are " +
        "the application layer's")]
    public void OnlyTheEightRecordedContracts_InheritTheMessagingLibrary()
    {
        // Restating a list is normally the wrong shape for a test — the set is what the code says,
        // and a test that repeats it is wrong in the same way. Here the list *is* the decision: ADR
        // 0002 records that the coupling blocks the outbox, and ADR 0012 records that it is accepted
        // for these members and no others. A ninth type reaching for Mediator is a new decision, and
        // this is the test that says so instead of letting it arrive as a diff nobody questions.
        (string Home, IEnumerable<Type> Candidates, string[] Recorded)[] homes =
        [
            ("the kernel", Solution.Kernel.DeclaredTypes(),
                ["IDomainEvent"]),
            // Interfaces only, in a layer that may declare handlers: a class that implements one
            // of the seven is using the trade, not widening it.
            ("the shared application layer", Solution.SharedApplication.DeclaredTypes().Where(type => type.IsInterface),
                [
                    "IDomainEventHandler`1",
                    "ICommandBase", "ICommand`1", "ICommandHandler`2",
                    "IQuery", "IQuery`1", "IQueryHandler`2"
                ]),
        ];

        homes
            .SelectMany(home =>
            {
                var touching = home.Candidates
                    .Where(type => type.GetInterfaces()
                        .Any(contract => contract.Namespace?.StartsWith("Mediator", StringComparison.Ordinal) == true))
                    .Select(type => type.Name)
                    .Selected($"type of {home.Home} inheriting a Mediator interface");

                return touching
                    .Except(home.Recorded, StringComparer.Ordinal)
                    .Select(name =>
                        $"'{name}' inherits a Mediator interface in {home.Home} and is not one of the " +
                        "types recorded there. Coupling a shared contract to a messaging library is a " +
                        "decision; it needs a record (ADR 0012, ADR 0108)")
                    .Concat(home.Recorded
                        .Except(touching, StringComparer.Ordinal)
                        .Select(name =>
                            $"'{name}' no longer inherits a Mediator interface in {home.Home}. If the " +
                            "coupling is being removed or moved, ADR 0012, ADR 0002 and ADR 0108 say " +
                            "something that is no longer true"));
            })
            .ShouldHold();
    }

    /// <summary>
    /// The application layer, knows neither persistence nor http.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "the application layer orchestrates the domain; it does not reach for a database or a request")]
    public void TheApplicationLayer_KnowsNeitherPersistenceNorHttp()
    {
        // One assembly at a time rather than InAssemblies: each result is asserted on its own, so a
        // failure names the layer that broke the rule instead of a merged set the reader then has to
        // sort out.
        foreach (var layer in (Assembly[])[.. Solution.Applications, Solution.LayeredApplication, Solution.CqrsApplication])
        {
            Types.InAssembly(layer)
                .Should()
                .NotHaveDependencyOnAny(TheOutsideWorld)
                .GetResult()
                .ShouldHold();
        }
    }

    /// <summary>
    /// No inner layer, registers a service.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "wiring is the composition root's job, and the inner layers have no composition root")]
    public void NoInnerLayer_RegistersAService()
    {
        Assembly[] inner =
        [
            Solution.Kernel, .. Solution.Domains, .. Solution.Applications,
            Solution.LayeredApplication, Solution.CqrsApplication
        ];

        foreach (var layer in inner)
        {
            Types.InAssembly(layer)
                .Should()
                .NotHaveDependencyOnAny("Microsoft.Extensions.DependencyInjection")
                .GetResult()
                .ShouldHold();
        }
    }

    /// <summary>
    /// Only the composition root, registers services.
    /// </summary>
    /// <remarks>
    /// One name is excused, and it is a pinned decision like the kernel's eight: a hosted service
    /// is a singleton by the framework's own fiat, so the outbox worker cannot inject the scoped
    /// processor it drives — opening a scope per batch is the documented pattern for exactly this
    /// shape, and it is resolution inside a boundary the host already composed, not registration
    /// (ADR 0025). Anything else in these layers reaching for the container is still a finding.
    /// </remarks>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "outside the inner layers, only the extension methods a host calls may register services")]
    public void OnlyTheCompositionRoot_RegistersServices()
    {
        foreach (var layer in (Assembly[])[.. Solution.Infrastructures, .. Solution.ApiLibraries])
        {
            Types.InAssembly(layer)
                .That()
                .DoNotResideInNamespaceEndingWith(".Extensions")
                .And()
                .DoNotHaveName("OutboxDeliveryWorker")
                .Should()
                .NotHaveDependencyOnAny("Microsoft.Extensions.DependencyInjection")
                .GetResult()
                .ShouldHold();
        }
    }

    /// <summary>
    /// No domain type, exposes a queryable.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "a repository hands out aggregates; it never hands out the query that would fetch them")]
    public void NoDomainType_ExposesAQueryable() =>
        Solution.Domains.DeclaredTypes()
            .Concat(Solution.Kernel.DeclaredTypes())
            .SelectMany(type => type.GetMethods()
                .Select(method => (type, member: method.Name, signature: Signature(method)))
                .Concat(type.GetProperties()
                    .Select(property => (type, member: property.Name, signature: new[] { property.PropertyType }))))
            .Selected("member of the domain or the kernel")
            .Where(member => member.signature.Any(LeaksPersistence))
            .Select(member =>
                $"{member.type.FullName}.{member.member} names a persistence type in its signature, " +
                "so the domain would have to know how it is stored to call it")
            .ShouldHold();

    private static Type[] Signature(System.Reflection.MethodInfo method) =>
        [method.ReturnType, .. method.GetParameters().Select(parameter => parameter.ParameterType)];

    private static bool LeaksPersistence(Type type)
    {
        IEnumerable<Type> candidates = type.IsGenericType
            ? new[] { type }.Concat(type.GetGenericArguments())
            : [type];

        return candidates.Any(candidate =>
            candidate.Namespace?.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) == true
            || (candidate.Namespace == "System.Linq"
                && candidate.Name.StartsWith("IQueryable", StringComparison.Ordinal))
            || (candidate.Namespace == "System.Linq"
                && candidate.Name.StartsWith("IOrderedQueryable", StringComparison.Ordinal)));
    }
}
