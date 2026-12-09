using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Application.IntegrationEvents;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// The line between what every module shares and what one module owns, and what keeps a move
/// across it from going quiet.
/// </summary>
/// <remarks>
/// ADR 0108 sorts this solution into two kinds of code — the shared layers, reusable by any module
/// and naming none, and the modules, each owning its business rules — and schedules the move that
/// makes the folders say so. A move of that size has one characteristic failure, and it is not a
/// red build: it is everything that was wired by hand and is read by no compiler. A consumer
/// nobody registered is never run. An assembly left off the mediator's list holds handlers nothing
/// calls. A project that fell out of every set in <see cref="Solution"/> is checked by no rule,
/// and every rule about its layer goes on passing over what is left.
/// <para>
/// So each of those hand-written lists is closed here against what the code declares, before the
/// first file moves — the rules are what the move is measured with, and a ruler made after the
/// cut measures nothing.
/// </para>
/// </remarks>
public sealed class ModuleRules
{
    /// <summary>The one project outside the shared layers a shared project may reference.</summary>
    /// <remarks>
    /// The words, which reference nothing themselves (ADR 0088) — so a shared adapter may load
    /// them without that edge leading anywhere.
    /// </remarks>
    private const string Translations = "TrainingHub.Translations";

    /// <summary>The type the mediator's source generator writes its registrations into.</summary>
    private const string GeneratedRegistration =
        "Microsoft.Extensions.DependencyInjection.MediatorDependencyInjectionExtensions";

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
            ["TrainingHub.DDD.Domain"] =
                "holds no source file: its whole contribution is an edge of the project graph",
            ["TrainingHub.DDD.Infrastructure"] =
                "holds no source file: its whole contribution is an edge of the project graph",
            ["TrainingHub.DDDWithCqrs.Domain"] =
                "holds no source file: its whole contribution is an edge of the project graph",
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
    /// The registration methods the shared layers and the modules publish for a host to call.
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
    /// No shared project, references a module.
    /// </summary>
    /// <remarks>
    /// Written as the closed list of what a shared project may reference rather than as a list of
    /// modules to refuse. A refusal has to be told about every module that will ever exist, and the
    /// one it has not heard of is the one that slips through; a permission needs telling about
    /// nothing. It also holds today, while the catalog still lives inside these projects and there
    /// is no module to name — the arrow is pinned before there is anything at its other end.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0108",
        "what every module shares references no module: the arrows run from a module to the shared " +
        "layers, and never back")]
    public void NoSharedProject_ReferencesAModule() =>
        ProjectGraph.Projects
            .Where(project => IsShared(project.Name)
                              && project.RelativePath.StartsWith("src/", StringComparison.Ordinal))
            .Selected("shared project")
            .SelectMany(project => project.ProjectReferences
                .Where(reference => !IsShared(reference) && reference != Translations)
                .Select(reference =>
                    $"{project.Name} references '{reference}'. A shared project is reusable by every " +
                    "module because it names none of them; this edge makes each module that loads " +
                    $"it depend on '{reference}' as well, and the day '{reference}' needs the shared " +
                    "layer in turn, the graph has a cycle"))
            .ShouldHold();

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
    /// Both directions are closed. A project in neither list is unseen; an entry of the second
    /// list that is under inspection after all, or names nothing, is a reason nobody needs
    /// anymore — and a stale exemption is how the next unseen project gets its excuse ready-made.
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

        product
            .Where(project => !inspected.Contains(project) && !ReadAnotherWay.ContainsKey(project))
            .Select(project =>
                $"{project} is in no set of Solution, so no rule that walks a layer ever reaches it. " +
                "Add an anchor type of its own to the set of its layer — or, if reflection has " +
                "nothing to say about it, declare it in ModuleRules.ReadAnotherWay with the reason")
            .Concat(ReadAnotherWay
                .Where(declared => inspected.Contains(declared.Key))
                .Select(declared =>
                    $"{declared.Key} is declared read another way ('{declared.Value}') and is under " +
                    "inspection all the same. The exemption says nothing anymore; remove it"))
            .Concat(ReadAnotherWay
                .Where(declared => !product.Contains(declared.Key, StringComparer.Ordinal))
                .Select(declared =>
                    $"'{declared.Key}' is declared read another way and no project under src/ carries " +
                    "that name. A renamed project keeps no exemption: the new name earns its own"))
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
    /// a matter of style: the same shared layers, the same modules, the same policies. Every
    /// registration method those publish is therefore called by both hosts or by neither — and by
    /// neither only when another registration method calls it in their place, the way the shared
    /// infrastructure adds the object storage and the mail relay itself.
    /// <para>
    /// The third case is the one a new module makes likely. A registration method nothing calls
    /// is not dead code to be tidied up later; it is a module whose services exist in no host,
    /// found the day a request needs one.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0108",
        "both hosts compose the same shared layers and the same modules: a registration method " +
        "one host calls, the other calls too, and one that nothing calls is a module left out of both")]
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
            .Selected("registration method the shared layers and the modules publish")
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

    /// <summary>Whether a project name is one of the shared layers': the kernel, or a layer over it.</summary>
    private static bool IsShared(string project) =>
        project.Equals("TrainingHub.Shared", StringComparison.Ordinal)
        || project.StartsWith("TrainingHub.Shared.", StringComparison.Ordinal);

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
