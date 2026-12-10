using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Application.IntegrationEvents;
using TrainingHub.Shared.Domain.Common;
using TrainingHub.Shared.Domain.Specifications;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// One domain model for two application styles, a module per bounded context, and what keeps a
/// change of that shape from going quiet.
/// </summary>
/// <remarks>
/// ADR 0108 sorts this solution into three kinds of code: what any bounded context could reuse and
/// that names none, what one context owns and both styles share, and what makes each style a
/// style. Two of its statements are lines of the project graph, and they are drawn here: neither
/// stack declares a domain model, and nothing generic references a bounded context.
/// <para>
/// The rest is about a failure that is not a red build. Moving a bounded context out of the
/// shared projects left everything that is wired by hand and read by no compiler: a consumer
/// nobody registered is never run, an assembly left off the mediator's list holds handlers
/// nothing calls, and a project that fell out of every set in <see cref="Solution"/> is checked
/// by no rule while every rule about its layer goes on passing over what is left. Each of those
/// hand-written lists is closed here against what the code declares — which is also what the next
/// bounded context will be measured with the day it arrives.
/// </para>
/// </remarks>
public sealed class ModuleRules
{
    /// <summary>The one project outside the generic layers a generic layer may reference.</summary>
    /// <remarks>
    /// The words, which reference nothing themselves (ADR 0088) — so a shared adapter may load
    /// them without that edge leading anywhere.
    /// </remarks>
    private const string Translations = "TrainingHub.Translations";

    /// <summary>The type the mediator's source generator writes its registrations into.</summary>
    private const string GeneratedRegistration =
        "Microsoft.Extensions.DependencyInjection.MediatorDependencyInjectionExtensions";

    /// <summary>
    /// The three projects whose whole contribution is an edge of the project graph.
    /// </summary>
    /// <remarks>
    /// Each stack keeps four layers, and three of the eight slots hold nothing of their own: the
    /// model is shared, and the layered stack has no read side to persist. They are exempt from
    /// inspection for one reason — there is no type in them to inspect — and that reason is
    /// checked rather than taken on trust: a source file added to one of them would be compiled
    /// into the product and read by no rule at all.
    /// </remarks>
    private static readonly IReadOnlyList<string> RoutingProjects =
    [
        "TrainingHub.DDD.Domain",
        "TrainingHub.DDD.Infrastructure",
        "TrainingHub.DDDWithCqrs.Domain"
    ];

    /// <summary>
    /// The projects of the product no rule reads through reflection, each with how it is read
    /// instead.
    /// </summary>
    /// <remarks>
    /// The other half of <see cref="Solution.Backend"/>, written down so that the two together are
    /// the whole of <c>src/</c>. Absent from one and from the other, a project is simply unseen —
    /// which is what this list exists to make impossible, and why an entry carries its reason
    /// rather than a bare name.
    /// </remarks>
    private static readonly IReadOnlyDictionary<string, string> ReadAnotherWay =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["TrainingHub.GeneratedClients"] =
                "one generated file: the rules read its project file and the generator's settings (ADR 0008)",
            [Translations] =
                "marker types and resource files: the localization rules read the .resx families (ADR 0088)",
            ["TrainingHub.Blazor"] =
                "the web host: its rules read its source files and its markup, layer by layer of its own",
            ["TrainingHub.Blazor.Client"] =
                "the WebAssembly client: its rules read its source files and its markup",
        };

    /// <summary>
    /// The registration methods the generic layers and the modules publish for a host to call.
    /// </summary>
    private static IEnumerable<MethodInfo> CompositionMethods =>
        Solution.Infrastructures.Concat(Solution.ApiLibraries)
            .DeclaredTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(method => method.IsDefined(typeof(ExtensionAttribute), inherit: false)
                             && method.GetParameters()[0].ParameterType == typeof(IServiceCollection));

    /// <summary>Each API host's entry point: its name for a message, and its code.</summary>
    private static IReadOnlyList<(string Host, string Code)> Programs { get; } =
    [
        .. Solution.Hosts.Zip(Layout.ApiHostPrograms, (host, program) =>
            (Host: host.GetName().Name!, Code: Code(Path.Combine(SourceTree.RepositoryRoot, program))))
    ];

    /// <summary>
    /// Neither stack, declares a domain model.
    /// </summary>
    /// <remarks>
    /// The premise of the repository, as a rule. The two stacks are two ways of driving one model,
    /// and they stay comparable only while the model is the same assembly on both sides: an
    /// aggregate, a value object or an event declared under <c>src/DDD</c> or
    /// <c>src/DDDWithCqrs</c> is a business rule one style has and the other does not — or, worse,
    /// one both have, written twice and free to drift.
    /// <para>
    /// Read off what a type <em>is</em> rather than where its file sits or what it is called: a
    /// class deriving from <c>Entity</c> is part of a model whatever its folder. The five
    /// assemblies of the two stacks are walked; their three routing projects hold no type at all,
    /// which <see cref="EveryProject_IsUnderInspection"/> holds them to.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0108",
        "the domain model is written once, in one project per bounded context, and both styles " +
        "reference the same assembly: neither stack declares a domain model")]
    public void NeitherStack_DeclaresADomainModel() =>
        Solution.Stacks
            .DeclaredTypes()
            .Selected("type a stack declares")
            .Select(type => (Type: type, Kind: DomainModelKind(type)))
            .Where(candidate => candidate.Kind is not null)
            .Select(candidate =>
                $"{candidate.Type.FullName} is {candidate.Kind}, declared in " +
                $"{candidate.Type.Assembly.GetName().Name}. A stack holds what makes its style a " +
                "style — application services, or commands and their handlers — and no part of the " +
                "model: declare it in the domain project of its bounded context, where both stacks " +
                "read the same type")
            .ShouldHold();

    /// <summary>
    /// No generic shared project, references a bounded context.
    /// </summary>
    /// <remarks>
    /// Written as the closed list of what a generic layer may reference rather than as a list of
    /// contexts to refuse. A refusal has to be told about every bounded context that will ever
    /// exist, and the one it has not heard of is the one that slips through; a permission needs
    /// telling about nothing. A generic layer may reference the kernel, another generic layer and
    /// the translations — so a context's domain and a module's layers are refused without being
    /// named, the catalog's today and the next one's the day it arrives.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0108",
        "Shared.Application, Shared.Infrastructure and Shared.Api reference no bounded context — " +
        "neither a context's domain nor a module")]
    public void NoGenericSharedProject_ReferencesABoundedContext()
    {
        var generic = Solution.GenericLayers
            .Select(assembly => assembly.GetName().Name!)
            .ToArray();

        string[] allowed = [Solution.Kernel.GetName().Name!, .. generic, Translations];

        generic
            .Select(ProjectGraph.Project)
            .Selected("generic shared project")
            .SelectMany(project => project.ProjectReferences
                .Selected($"reference on {project.Name}")
                .Where(reference => !allowed.Contains(reference, StringComparer.Ordinal))
                .Select(reference =>
                    $"{project.Name} references '{reference}'. A generic layer is reusable by every " +
                    "bounded context because it names none of them; this edge makes each context " +
                    $"that loads it depend on '{reference}' as well, and the day '{reference}' needs " +
                    "the generic layer in turn, the graph has a cycle"))
            .ShouldHold();
    }

    /// <summary>
    /// Every project, is under inspection.
    /// </summary>
    /// <remarks>
    /// The rule the others stand on. <see cref="Solution"/> names assemblies through types, which
    /// makes a rename a compile error — and makes a <em>new</em> project nothing at all: nobody is
    /// obliged to add it anywhere, and every rule that walks a layer goes on walking the old one.
    /// Measured rather than supposed, while this record was being prepared: with the catalog moved
    /// out from under the single marker each layer used to have, the rules about the domain went
    /// on passing over an assembly that no longer held one.
    /// <para>
    /// Every direction is closed. A project in no list is unseen; an entry of the second list
    /// that is under inspection after all, or names nothing, is a reason nobody needs anymore —
    /// and a stale exemption is how the next unseen project gets its excuse ready-made; and a
    /// routing project that gained a source file is no longer what its exemption says it is.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0108",
        "a layer is a set of assemblies, and every project of the product is in one or says how it " +
        "is read instead: a project in no set is a project no rule sees")]
    public void EveryProject_IsUnderInspection()
    {
        var inspected = Solution.Backend
            .Select(assembly => assembly.GetName().Name)
            .ToHashSet(StringComparer.Ordinal);

        var product = ProjectGraph.Projects
            .Where(project => project.RelativePath.StartsWith("src/", StringComparison.Ordinal))
            .Select(project => project.Name)
            .Selected("project of the product");

        var exempt = ReadAnotherWay.Keys.Concat(RoutingProjects).ToArray();

        product
            .Where(project => !inspected.Contains(project) && !exempt.Contains(project, StringComparer.Ordinal))
            .Select(project =>
                $"{project} is in no set of Solution, so no rule that walks a layer ever reaches it. " +
                "Add an anchor type of its own to the set of its layer — or, if reflection has " +
                "nothing to say about it, declare it in ModuleRules.ReadAnotherWay with the reason")
            .Concat(exempt
                .Where(inspected.Contains)
                .Select(declared =>
                    $"{declared} is declared read another way and is under inspection all the same. " +
                    "The exemption says nothing anymore; remove it"))
            .Concat(exempt
                .Where(declared => !product.Contains(declared, StringComparer.Ordinal))
                .Select(declared =>
                    $"'{declared}' is declared read another way and no project under src/ carries " +
                    "that name. A renamed project keeps no exemption: the new name earns its own"))
            .Concat(RoutingProjects
                .Where(routing => product.Contains(routing, StringComparer.Ordinal))
                .SelectMany(SourceFilesOf)
                .Select(file =>
                    $"'{file}' is a source file in a routing project. Those three hold no type, " +
                    "which is the one reason no rule inspects them: code placed there is compiled " +
                    "into the product and read by nothing. It belongs in a project of a set — and " +
                    "if it is part of a domain model, in the domain of its bounded context"))
            .ShouldHold();
    }

    /// <summary>
    /// Every integration event consumer, is registered.
    /// </summary>
    /// <remarks>
    /// The mirror of <c>EveryIntegrationEvent_IsConsumed</c>, one step later. That rule asks
    /// whether a class exists; this one asks whether the container was told. The dispatcher
    /// resolves the consumers of a fact from the container, delivers to the ones it gets, and the
    /// worker marks the message processed — so a consumer that exists and was never registered
    /// fails nothing. It is a welcome email that is not sent, or a search index that stops
    /// following the catalog, with a clean ledger to show for it.
    /// <para>
    /// The container is the one the hosts build: the registration methods both of them call are
    /// run here, over an empty configuration, and what they registered is read back. Nothing is
    /// resolved, so nothing needs a database. A consumer registered in a method no host calls
    /// counts as unregistered, because it is.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0108",
        "a consumer is registered by whoever owns it, exactly once: the worker delivers a fact to " +
        "the consumers the container knows, and marks it processed either way")]
    public void EveryIntegrationEventConsumer_IsRegistered()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        var compositions = CompositionMethods
            .Where(method => Solution.Infrastructures.Contains(method.DeclaringType!.Assembly)
                             && !method.IsGenericMethodDefinition
                             && method.GetParameters().Select(parameter => parameter.ParameterType)
                                 .SequenceEqual([typeof(IServiceCollection), typeof(IConfiguration)])
                             && Programs.All(program => Calls(program.Code, method.Name)))
            .Selected("infrastructure registration method both hosts call");

        foreach (var composition in compositions)
        {
            composition.Invoke(null, [services, configuration]);
        }

        var registered = services
            .Where(descriptor => descriptor.ServiceType.IsGenericType
                                 && descriptor.ServiceType.GetGenericTypeDefinition() == typeof(IIntegrationEventHandler<>))
            .Select(descriptor => (Event: descriptor.ServiceType.GetGenericArguments()[0], Consumer: descriptor.ImplementationType))
            .ToArray();

        var declared = Solution.Applications.DeclaredTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .SelectMany(consumer => consumer.GetInterfaces()
                .Where(contract => contract.IsGenericType
                                   && contract.GetGenericTypeDefinition() == typeof(IIntegrationEventHandler<>))
                .Select(contract => (Event: contract.GetGenericArguments()[0], Consumer: (Type?)consumer)))
            .Selected("integration event consumer");

        declared
            .Where(pair => !registered.Contains(pair))
            .Select(pair =>
                $"{pair.Consumer!.Name} consumes {pair.Event.Name} and none of " +
                $"{string.Join(", ", compositions.Select(composition => composition.Name))} registers it. " +
                "The worker would deliver the fact to the consumers it finds, mark it processed, and " +
                "this one would never run — with nothing failed and nothing logged")
            .Concat(registered
                .GroupBy(pair => pair)
                .Where(group => group.Count() > 1)
                .Select(group =>
                    $"{group.Key.Consumer?.Name} is registered {group.Count()} times for " +
                    $"{group.Key.Event.Name}. A consumer has one owner, and the owner registers it once"))
            .ShouldHold();
    }

    /// <summary>
    /// Every assembly holding a handler, is given to the mediator.
    /// </summary>
    /// <remarks>
    /// Each host tells the mediator's source generator where to look, in a list of assemblies
    /// written by hand in its <c>Program.cs</c>. The generator defends half of that list itself: a
    /// message it can see and finds no handler for is MSG0005, which this build treats as an
    /// error, so dropping the assembly that holds the handlers of messages still on the list is a
    /// red build already.
    /// <para>
    /// What it cannot refuse is what it was never shown. An assembly left off the list
    /// <em>together with</em> the messages it handles compiles without a word — measured while
    /// this record was prepared, by taking the domain events and their handlers off one host's
    /// list at once: zero diagnostics, and eighteen handlers nothing calls. Publishing to no
    /// handler is not an error, so the facts those handlers stage are simply never announced.
    /// That is exactly the shape of a new module, whose messages and handlers arrive together in
    /// assemblies no list has heard of.
    /// </para>
    /// <para>
    /// The list is not parsed. What the generator made of it is: the registration method it wrote
    /// into the host is run by reflection, and every handler the host can reach through its
    /// project references has to be among the types that method registers. That is the fact the
    /// list exists to produce, so it is the fact checked — a list reworded, split or computed
    /// keeps passing as long as it still names everything.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0108",
        "each host hands the mediator every assembly that declares a handler: the list is written " +
        "by hand, and an assembly left off it holds handlers nothing calls")]
    public void EveryAssemblyHoldingAHandler_IsGivenToTheMediator() =>
        Solution.Hosts
            .Selected("API host")
            .SelectMany(host =>
            {
                var known = KnownToTheMediatorOf(host);

                return HandlersReachableFrom(host)
                    .Selected($"handler {host.GetName().Name} can reach")
                    .Where(handler => !known.Contains(handler))
                    .GroupBy(handler => handler.Assembly.GetName().Name)
                    .Select(unseen =>
                        $"{host.GetName().Name} gives its mediator no assembly that covers {unseen.Key}, " +
                        $"which declares {string.Join(", ", unseen.Select(handler => handler.Name).Order(StringComparer.Ordinal))}. " +
                        "Name a type of that assembly in the Assemblies list of the host's AddMediator " +
                        "call: until then these handlers compile, and are never called");
            })
            .ShouldHold();

    /// <summary>
    /// Both api hosts, compose the same modules.
    /// </summary>
    /// <remarks>
    /// The two hosts are one product written in two styles, and what they are composed of is not
    /// a matter of style: the same generic layers, the same modules, the same policies. Every
    /// registration method those publish is therefore called by both hosts or by neither — and by
    /// neither only when another registration method calls it in their place, the way the
    /// catalog's module registers its context and the outbox it hosts.
    /// <para>
    /// The third case is the one a new module makes likely. A registration method nothing calls
    /// is not dead code to be tidied up later; it is a module whose services exist in no host,
    /// found the day a request needs one.
    /// </para>
    /// <para>
    /// The methods are read off the assemblies rather than listed: a module that arrives with an
    /// <c>AddTrainingSchedulingAuthorization</c> of its own is held to both hosts by joining the
    /// sets in <see cref="Solution"/>, with no line added here.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0108",
        "each owner composes itself, and both hosts call every one: a registration method one " +
        "host calls, the other calls too, and one that nothing calls is a module left out of both")]
    public void BothApiHosts_ComposeTheSameModules()
    {
        var hostPrograms = Layout.ApiHostPrograms
            .Select(program => Path.Combine(SourceTree.RepositoryRoot, program))
            .ToHashSet(StringComparer.Ordinal);

        var elsewhere = string.Join('\n', SourceTree.SourceFiles
            .Where(file => SourceTree.Relative(file).StartsWith("src/", StringComparison.Ordinal)
                           && !hostPrograms.Contains(file))
            .Select(Code));

        CompositionMethods
            .Select(method => method.Name)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Selected("registration method the generic layers and the modules publish")
            .SelectMany(method => LeftOut(method, elsewhere))
            .ShouldHold();
    }

    /// <summary>
    /// What is wrong with how a registration method is called, if anything: by one host and not
    /// the other, or by nothing at all.
    /// </summary>
    private static IEnumerable<string> LeftOut(string method, string elsewhere)
    {
        var calling = Programs.Where(program => Calls(program.Code, method)).ToArray();

        if (calling.Length == Programs.Count)
        {
            yield break;
        }

        if (calling.Length > 0)
        {
            yield return
                $"{method} is called by {string.Join(" and ", calling.Select(program => program.Host))} " +
                $"and not by {string.Join(" and ", Programs.Except(calling).Select(program => program.Host))}. " +
                "The two hosts are one product in two styles: what one is composed of, the other is too";
        }
        else if (!Calls(elsewhere, method))
        {
            yield return
                $"nothing calls {method}: neither host, and no registration method on their behalf. " +
                "What it registers exists in no container";
        }
    }

    /// <summary>
    /// What part of a domain model a type is, or <see langword="null"/> when it is none.
    /// </summary>
    /// <remarks>
    /// The building blocks ADR 0014 and the domain's own rules know by their base: an entity or an
    /// aggregate, a value object, a typed identifier, a domain event, a specification — and a
    /// domain service, which has no base and is recognized by the name ADR 0036 reserves for it.
    /// </remarks>
    private static string? DomainModelKind(Type type) => type switch
    {
        _ when Inherits(type, typeof(AggregateRoot<>)) => "an aggregate",
        _ when Inherits(type, typeof(Entity<>)) => "an entity",
        _ when Inherits(type, typeof(EntityId<>)) => "a typed identifier",
        _ when typeof(ValueObject).IsAssignableFrom(type) => "a value object",
        _ when typeof(IDomainEvent).IsAssignableFrom(type) => "a domain event",
        _ when type.GetInterfaces().Any(contract =>
            contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(ISpecification<>)) => "a specification",
        _ when type.Name.EndsWith("DomainService", StringComparison.Ordinal) => "a domain service",
        _ => null
    };

    /// <summary>Whether a type derives, at any depth, from an open generic base class.</summary>
    private static bool Inherits(Type type, Type openBase)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.IsGenericType && current.GetGenericTypeDefinition() == openBase)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The source files a project's folder holds, relative to the repository root.</summary>
    private static IEnumerable<string> SourceFilesOf(string project)
    {
        var path = ProjectGraph.Project(project).RelativePath;
        var folder = path[..(path.LastIndexOf('/', StringComparison.Ordinal) + 1)];

        return SourceTree.SourceFiles
            .Select(SourceTree.Relative)
            .Where(file => file.StartsWith(folder, StringComparison.Ordinal));
    }

    /// <summary>
    /// A source file's code: its lines without the ones that are a comment from their first character.
    /// </summary>
    /// <remarks>
    /// Enough for what is asked of it here — whether a method is called — and it matters: these
    /// files explain their registrations at length, and a sentence that mentions a call is not one.
    /// </remarks>
    private static string Code(string path) =>
        string.Join('\n', SourceTree.ReadLines(path)
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));

    /// <summary>Whether code calls a method by that name, generic or not.</summary>
    private static bool Calls(string code, string method) =>
        code.Contains($".{method}(", StringComparison.Ordinal)
        || code.Contains($".{method}<", StringComparison.Ordinal);

    /// <summary>
    /// Every handler class declared in an assembly the host is built from.
    /// </summary>
    /// <remarks>
    /// Reach is read from the project graph rather than from the assembly's references: the
    /// compiler drops a reference no type happens to use, and an assembly whose handlers the host
    /// never names is precisely one it would drop.
    /// </remarks>
    private static IEnumerable<Type> HandlersReachableFrom(Assembly host)
    {
        var reach = ProjectGraph.Closure(host.GetName().Name!);

        return Solution.Backend
            .Where(assembly => assembly == host || reach.Contains(assembly.GetName().Name!))
            .Distinct()
            .DeclaredTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false })
            .Where(type => type.GetInterfaces().Any(contract =>
                contract.Namespace?.Equals("Mediator", StringComparison.Ordinal) == true
                && contract.Name.Contains("Handler", StringComparison.Ordinal)));
    }

    /// <summary>
    /// The types a host's mediator registers, read by running the method the generator wrote.
    /// </summary>
    /// <remarks>
    /// The generated method refuses every service lifetime but the one the host's own
    /// <c>AddMediator</c> call was compiled with, and says so by throwing. The lifetime is the
    /// host's business and not this rule's, so the rule does not restate it: the three are tried
    /// in turn, and the one accepted is the one in force.
    /// </remarks>
    private static IReadOnlySet<Type> KnownToTheMediatorOf(Assembly host)
    {
        var register = host.GetType(GeneratedRegistration)?
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .SingleOrDefault(method => method.Name == "AddMediator" && method.GetParameters().Length == 2)
            ?? throw new InvalidOperationException(
                $"{host.GetName().Name} declares no {GeneratedRegistration}.AddMediator(services, options). " +
                "This rule reads the registrations the mediator's source generator writes into each " +
                "host; a generator that names them differently needs the rule taught where to look, " +
                "not the rule removed.");

        var options = register.GetParameters()[1].ParameterType.GetGenericArguments()[0];
        var configured = Expression.Parameter(options);

        foreach (var lifetime in Enum.GetValues<ServiceLifetime>())
        {
            var services = new ServiceCollection();
            var configure = Expression.Lambda(
                    typeof(Action<>).MakeGenericType(options),
                    Expression.Assign(
                        Expression.Property(configured, "ServiceLifetime"),
                        Expression.Constant(lifetime)),
                    configured)
                .Compile();

            try
            {
                register.Invoke(null, [services, configure]);
            }
            catch (TargetInvocationException)
            {
                continue;
            }

            return services
                .Select(descriptor => descriptor.ImplementationType)
                .OfType<Type>()
                .ToHashSet();
        }

        throw new InvalidOperationException(
            $"{host.GetName().Name}'s generated AddMediator accepted no service lifetime, so what it " +
            "registers could not be read.");
    }
}
