using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Api.Contracts;
using TrainingHub.Shared.Application.Accounts;
using TrainingHub.Shared.Common.Pagination;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using NetArchTest.Rules;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// Where HTTP stops and the application begins, and what the two hosts owe each other.
/// </summary>
/// <remarks>
/// This repository publishes one API from two implementations, and claims a client generated from
/// either fits both. That claim is worth exactly as much as the mechanism that keeps it true. Until
/// now the mechanism was a hand-written list of seven operations out of thirteen, in a test that
/// explained it could do no better because it only ever sees the host it runs against. A project
/// that references both hosts is not under that constraint.
/// </remarks>
public sealed partial class HttpBoundaryRules
{
    private static IReadOnlyList<Type> Controllers { get; } =
    [
        .. Solution.Hosts
            .SelectMany(host => host.DeclaredTypes())
            .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
            .OrderBy(type => type.FullName, StringComparer.Ordinal)
    ];

    private static IEnumerable<(Type Controller, MethodInfo Action)> Actions =>
        Controllers.SelectMany(controller => controller
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(action => action.GetCustomAttributes<HttpMethodAttribute>(inherit: true).Any())
            .Select(action => (controller, action)));

    /// <summary>
    /// Every controller, derives from one of the six shared bases.
    /// </summary>
    /// <remarks>
    /// Two until the administration got endpoints. The third exists because the second stopped being
    /// neutral: <c>ApiControllerBase</c> carries <c>TrainerPolicy</c> since ADR 0051, and a policy on
    /// an action is combined with its controller's rather than replacing it, so an administrative
    /// action could not have been hosted there.
    /// <para>
    /// The fourth arrived with the public catalog (ADR 0059), and for the same mechanical reason
    /// read the other way round: an anonymous action hosted on either of those two would inherit a
    /// policy it cannot satisfy. It is the one base that declares no 401 and no 403, because it can
    /// answer neither.
    /// </para>
    /// <para>
    /// The fifth arrived with enrollment (ADR 0127), for the second mechanical reason again: a
    /// member who offers no training enrolls, and an action hosted under the trainer's base would
    /// demand a trainer.
    /// </para>
    /// <para>
    /// The sixth is the fourth made context-free (ADR 0128): Scheduling had a visitor's read to
    /// serve, and an open base declared in the catalog's library is one it cannot reference. The
    /// catalog's base now narrows it.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0011",
        "every controller inherits the same base, so what is true of one endpoint is true of all of them")]
    public void EveryController_DerivesFromOneOfTheSixSharedBases() =>
        Controllers
            .Selected("controller")
            .Where(controller => controller.BaseType?.Name is not
                ("ApiControllerBase" or "AuthControllerBase" or "AdministrationControllerBase"
                 or "CatalogControllerBase" or "MemberControllerBase" or "AnonymousControllerBase"))
            .Select(controller =>
                $"{controller.FullName} derives from {controller.BaseType?.Name}, so it inherits none of " +
                "the authorization, routing or error-shape decisions the bases carry")
            .ShouldHold();

    /// <summary>
    /// Every controller base, is abstract.
    /// </summary>
    [Fact]
    [ArchitectureRule("0011",
        "the controller bases are abstract, or MVC discovers them as controllers of their own")]
    public void EveryControllerBase_IsAbstract() =>
        Solution.ApiLibraries.DeclaredTypes()
            .Where(type => type.Name.EndsWith("ControllerBase", StringComparison.Ordinal))
            .Selected("shared controller base")
            .Where(type => !type.IsAbstract)
            .Select(type =>
                $"{type.FullName} is not abstract. [ApiController] derives from ControllerAttribute, " +
                "so a concrete base is discovered as a controller and publishes its own routes")
            .ShouldHold();

    /// <summary>
    /// No controller, takes a repository or a db context.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "a controller talks to the application layer; it never opens the database itself")]
    public void NoController_TakesARepositoryOrADbContext() =>
        Controllers
            .SelectMany(controller => controller
                .GetConstructors()
                .SelectMany(constructor => constructor.GetParameters())
                .Select(parameter => (controller, parameter)))
            .Selected("controller constructor parameter")
            .Where(pair => pair.parameter.ParameterType.Name.EndsWith("Repository", StringComparison.Ordinal)
                           || pair.parameter.ParameterType.Name.EndsWith("DbContext", StringComparison.Ordinal))
            .Select(pair =>
                $"{pair.controller.FullName} takes {pair.parameter.ParameterType.Name}, which puts a " +
                "persistence concern one method call from an HTTP request")
            .ShouldHold();

    /// <summary>
    /// No controller, depends on infrastructure.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "the hosts reach infrastructure from their composition root, and from nowhere else")]
    public void NoController_DependsOnInfrastructure()
    {
        foreach (var host in Solution.Hosts)
        {
            Types.InAssembly(host)
                .That()
                .HaveNameEndingWith("Controller")
                .Should()
                .NotHaveDependencyOnAny(
                    "TrainingHub.Shared.Infrastructure",
                    "TrainingHub.Shared.Catalog.Infrastructure",
                    "TrainingHub.DDDWithCqrs.Catalog.Infrastructure",
                    "Microsoft.EntityFrameworkCore")
                .GetResult()
                .ShouldHold();
        }
    }

    /// <summary>
    /// The shared api layer, names no domain type.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "the API layer speaks to the application layer; the domain is two layers further in")]
    public void TheSharedApiLayer_NamesNoDomainType() =>
        // True since the authorization policy and the token service stopped asking a repository for
        // an aggregate to read one field out of it. Before that, this rule had two exceptions and
        // was therefore not a rule.
        Types.InAssemblies(Solution.ApiLibraries)
            .Should()
            .NotHaveDependencyOnAny("TrainingHub.Shared.Catalog.Domain")
            .GetResult()
            .ShouldHold();

    /// <summary>
    /// Every http contract, lives in a contracts namespace.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "the HTTP contracts are the boundary's own vocabulary, and they stay on it")]
    public void EveryHttpContract_LivesInAContractsNamespace() =>
        Solution.Backend
            .SelectMany(assembly => assembly.DeclaredTypes())
            .Selected("type in the backend")
            .Where(type => IsNamedForTheBoundary(type.Name))
            .Where(type => type.Namespace?.Contains(".Api.Contracts", StringComparison.Ordinal) != true)
            .Select(type =>
                $"{type.FullName} is named as an HTTP contract but does not live in an " +
                "*.Api.Contracts namespace, so nothing keeps it on the boundary")
            .ShouldHold();

    /// <summary>
    /// Every type on the boundary, is a contract.
    /// </summary>
    /// <remarks>
    /// The converse of the rule above, and the one that can actually be violated. That one's
    /// population is <em>types already named as contracts</em>, so a type that is a contract and is
    /// not named like one is not in it — the convention was checked in the direction where breaking
    /// it is impossible. Three types had been sitting in the gap since before this suite existed:
    /// the auth request and response bodies, declared at the bottom of <c>AuthControllerBase.cs</c>
    /// as <c>RegisterRequest</c>, <c>LoginRequest</c> and <c>LoginResponse</c> — in the generated
    /// client, consumed by the Blazor front, and named by nothing that would notice.
    /// <para>
    /// The population here comes from the actions: what they bind and what they answer, unwrapped
    /// through <c>Task</c>, <c>ActionResult</c> and the generic contracts, plus the types the
    /// <c>ProducesResponseType</c> attributes declare — an action that answers a bare
    /// <c>ActionResult</c> names its body there and nowhere else. See ADR 0042.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0042",
        "every type an action binds or answers is a contract, declared under Contracts/: what the " +
        "boundary publishes comes from a closed vocabulary")]
    [ArchitectureRule("0048",
        "a published contract is named *HttpRequest or *HttpResponse, with the qualifier in front")]
    public void EveryTypeOnTheBoundary_IsAContract() =>
        Actions
            .Selected("controller action")
            .SelectMany(entry => TypesOnTheBoundary(entry.Action)
                .Select(type => (entry.Controller, entry.Action, Type: type)))
            .Where(entry => Solution.Backend.Contains(entry.Type.Assembly))
            .Where(entry => !IsAContract(entry.Type))
            .Select(entry => entry.Type)
            .Distinct()
            .Select(type =>
                $"{type.FullName} is bound or answered by an action, and is not a contract: a " +
                "published type is named *HttpRequest or *HttpResponse and declared under " +
                "Contracts/. ADR 0042 closed the boundary's vocabulary and ADR 0048 put the " +
                "qualifier in front — move it, or stop publishing it")
            .ShouldHold();

    /// <summary>Whether a type is a contract by both halves of the convention.</summary>
    private static bool IsAContract(Type type) =>
        IsNamedForTheBoundary(Bare(type))
        && type.Namespace?.Contains(".Api.Contracts", StringComparison.Ordinal) == true;

    /// <summary>
    /// Whether a name says, in front, that the type belongs to the HTTP boundary.
    /// </summary>
    /// <remarks>
    /// The one place the convention is spelled, so the rules below and the one above cannot drift
    /// apart. In front rather than at the end since ADR 0048, which is also why no rule may ask
    /// "does this end in Request" to place a type: <c>CreateTrainerHttpRequest</c> and the
    /// application layer's <c>TrainerEditionRequest</c> both do.
    /// </remarks>
    private static bool IsNamedForTheBoundary(string name) =>
        name.EndsWith("HttpRequest", StringComparison.Ordinal)
        || name.EndsWith("HttpResponse", StringComparison.Ordinal);

    /// <summary>A type's name without the arity a generic carries — <c>PagedHttpResponse`1</c>.</summary>
    private static string Bare(Type type) =>
        type.Name.Split('`', 2)[0];

    /// <summary>
    /// Every type an action puts on the wire: what it binds, what it answers, and what its
    /// <c>ProducesResponseType</c> attributes declare.
    /// </summary>
    private static IEnumerable<Type> TypesOnTheBoundary(MethodInfo action) =>
        action.GetParameters()
            .Select(parameter => parameter.ParameterType)
            .Where(type => type != typeof(CancellationToken))
            .Concat([action.ReturnType])
            .Concat(action.GetCustomAttributes<ProducesResponseTypeAttribute>(inherit: true)
                .Select(attribute => attribute.Type))
            .SelectMany(Unwrap)
            .Distinct();

    /// <summary>
    /// The published types inside a declared one: <c>Task</c> and <c>ActionResult</c> are plumbing,
    /// a generic contract publishes itself and what it carries.
    /// </summary>
    private static IEnumerable<Type> Unwrap(Type type)
    {
        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition();

            if (definition == typeof(Task<>) || definition == typeof(ActionResult<>))
            {
                return type.GetGenericArguments().SelectMany(Unwrap);
            }

            return type.GetGenericArguments().SelectMany(Unwrap).Concat([type]);
        }

        return [type];
    }

    /// <summary>
    /// No inner layer, names an http contract.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "commands, queries and application DTOs stop at the boundary: the layers below never see a contract")]
    public void NoInnerLayer_NamesAnHttpContract()
    {
        Assembly[] inner =
        [
            Solution.Kernel, .. Solution.Domains, .. Solution.Applications,
            .. Solution.LayeredApplications, .. Solution.CqrsApplications,
            .. Solution.Infrastructures, .. Solution.CqrsInfrastructures
        ];

        inner
            .SelectMany(assembly => assembly.DeclaredTypes())
            .Selected("type below the boundary")
            .SelectMany(type => type
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .SelectMany(method => new[] { method.ReturnType }
                    .Concat(method.GetParameters().Select(parameter => parameter.ParameterType))
                    .Select(named => (type, member: method.Name, named))))
            .Where(usage => IsHttpContract(usage.named))
            .Select(usage =>
                $"{usage.type.FullName}.{usage.member} names {usage.named.Name}, an HTTP contract, " +
                "below the layer that is supposed to own it")
            .ShouldHold();
    }

    /// <summary>Every layer below the HTTP boundary, with the name a failure calls it by.</summary>
    private static readonly (string Layer, Assembly Assembly)[] LayersInsideTheBoundary =
    [
        (Layer: "the kernel", Assembly: Solution.Kernel),
        (Layer: "the domain", Assembly: Solution.Domain),
        (Layer: "the scheduling domain", Assembly: Solution.SchedulingDomain),
        (Layer: "the shared application layer", Assembly: Solution.SharedApplication),
        (Layer: "the catalog's application layer", Assembly: Solution.CatalogApplication),
        (Layer: "the scheduling application layer", Assembly: Solution.SchedulingApplication),
        .. Solution.LayeredApplications.Select(assembly => (Layer: "the layered application", Assembly: assembly)),
        .. Solution.CqrsApplications.Select(assembly => (Layer: "the CQRS application layer", Assembly: assembly)),
        (Layer: "the shared infrastructure", Assembly: Solution.SharedInfrastructure),
        (Layer: "the catalog's infrastructure", Assembly: Solution.CatalogInfrastructure),
        (Layer: "the scheduling infrastructure", Assembly: Solution.SchedulingInfrastructure),
        .. Solution.CqrsInfrastructures.Select(assembly => (Layer: "the CQRS infrastructure layer", Assembly: assembly))
    ];

    /// <summary>
    /// No inner layer, declares a type named for the transport.
    /// </summary>
    /// <remarks>
    /// The neighbor above catches an inner layer that <em>uses</em> a contract — one appearing in a
    /// public signature below the boundary. This one catches an inner layer that <em>declares</em> a
    /// type wearing the boundary's name, which no signature need ever expose, and which the neighbor
    /// would therefore miss until somebody passed it around.
    /// <para>
    /// It is the half of ADR 0048 the rename could not carry on its own. While the boundary's types ended
    /// in <c>RequestHttp</c>, the two vocabularies were separable by suffix and nothing had to say
    /// so: an application input ended in <c>Request</c>, a contract did not. Now that a contract ends
    /// in <c>HttpRequest</c>, both end in <c>Request</c>, and the only thing left that tells them
    /// apart is which assembly declares them.
    /// </para>
    /// <para>
    /// So the rule is per assembly rather than per string, and it guards the direction that matters:
    /// a type named for the transport, declared inside. The kernel, the domain, both application
    /// layers and infrastructure answer to callers that never crossed HTTP — a name from the boundary
    /// there is either a contract that leaked inwards or an inner type pretending to be one, and both
    /// are the confusion ADR 0042 gave the boundary a vocabulary to prevent.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0048",
        "the HTTP qualifier belongs to the API assemblies: an inner layer names no *HttpRequest and no " +
        "*HttpResponse, whatever its own suffixes look like")]
    public void NoInnerLayer_DeclaresATypeNamedForTheTransport() =>
        LayersInsideTheBoundary
            .SelectMany(layer => layer.Assembly.DeclaredTypes().Select(type => (layer.Layer, Type: type)))
            .Selected("type declared inside the boundary")
            .Where(entry => IsNamedForTheBoundary(Bare(entry.Type)))
            .Select(entry =>
                $"{entry.Type.FullName} is named for the HTTP boundary and is declared in " +
                $"{entry.Layer}. A contract belongs under *.Api.Contracts; what this layer takes is a " +
                "*Request and what it answers is a *Dto, and neither wears the transport's name")
            .ShouldHold();

    /// <summary>
    /// No http response, publishes the concurrency token.
    /// </summary>
    [Fact]
    [ArchitectureRule("0010",
        "the concurrency token is a header, never a field of the body a client reads")]
    public void NoHttpResponse_PublishesTheConcurrencyToken() =>
        Solution.Backend
            .SelectMany(assembly => assembly.DeclaredTypes())
            .Where(type => type.Name.EndsWith("HttpResponse", StringComparison.Ordinal))
            .Selected("HTTP response contract")
            .SelectMany(type => type.GetProperties().Select(property => (type, property)))
            .Where(pair => pair.property.Name.Equals("RowVersion", StringComparison.Ordinal))
            .Select(pair =>
                $"{pair.type.FullName} publishes RowVersion in its body. The version travels as an " +
                "ETag; a second copy in the payload is a second thing to keep in step")
            .ShouldHold();

    /// <summary>
    /// Both hosts, publish the same operations.
    /// </summary>
    [Fact]
    [ArchitectureRule("0008",
        "a client generated from either host fits both, which is only true if both publish the same operations")]
    public void BothHosts_PublishTheSameOperations()
    {
        var layered = Published(Solution.LayeredApis).Selected("operation published by the layered host");
        var cqrs = Published(Solution.CqrsApis).Selected("operation published by the CQRS host");

        layered.Except(cqrs, StringComparer.Ordinal)
            .Select(operation => $"'{operation}' is published by the layered host and not by the CQRS one")
            .Concat(cqrs.Except(layered, StringComparer.Ordinal)
                .Select(operation => $"'{operation}' is published by the CQRS host and not by the layered one"))
            .ShouldHold();
    }

    /// <summary>
    /// Both hosts, register the document once per API library, the shared one last.
    /// </summary>
    /// <remarks>
    /// The framework's generator describes a contract from the XML documentation of the project
    /// that registers the document, and of the projects under it. Since ADR 0109 the contracts are
    /// declared in two libraries, so the document is registered from each — and the order is part
    /// of what is published. Registered first, the shared library has its own contracts described
    /// again by the catalog's registration, from the outside and in another rendering; dropped,
    /// the catalog's registration leaves its contracts published without a word. Neither fails a
    /// build or a request, which is why a rule reads the lines.
    /// <para>
    /// Since ADR 0110 the catalog's registration is made by the catalog's module, which the host
    /// takes in through one call. So the rule reads both files: the module registers the catalog's
    /// document, and the host calls the module before it registers the shared library's.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0109",
        "the OpenAPI document is registered once per API library, the shared one last, so every contract is described by the library that declares it")]
    public void BothApiHosts_RegisterTheDocumentOncePerLibrary_TheSharedOneLast()
    {
        (string Program, string Module)[] stacks =
        [
            (Path.Combine("src", "DDD", "TrainingHub.DDD.Host", "Program.cs"),
                Path.Combine("src", "DDD", "Catalog", "TrainingHub.DDD.Catalog.Api", "Extensions", "CatalogModuleExtensions.cs")),
            (Path.Combine("src", "DDDWithCqrs", "TrainingHub.DDDWithCqrs.Host", "Program.cs"),
                Path.Combine("src", "DDDWithCqrs", "Catalog", "TrainingHub.DDDWithCqrs.Catalog.Api", "Extensions", "CatalogModuleExtensions.cs")),
        ];

        stacks
            .Selected("API host Program.cs and the catalog module it takes in")
            .SelectMany(stack =>
            {
                var program = CodeOf(stack.Program);
                var module = CodeOf(stack.Module);

                var catalog = Array.FindIndex(program, line => line.Contains("AddCatalogModule(", StringComparison.Ordinal));
                var shared = Array.FindIndex(program, line => line.Contains("AddApiOpenApi()", StringComparison.Ordinal));
                var registered = module.Any(line => line.Contains("AddCatalogOpenApi()", StringComparison.Ordinal));

                return catalog < 0 || shared < 0 || !registered
                    ? [$"{stack.Program} does not register the document from both API libraries: the shared " +
                       $"one itself, and the catalog's through {stack.Module}. The contracts of the one it " +
                       "leaves out are published from their types alone, without a description"]
                    : catalog > shared
                        ? [$"{stack.Program} registers the shared library's document before the catalog's. The " +
                           "catalog's registration then describes the shared contracts a second time, from " +
                           "the outside, and the published descriptions change (ADR 0109)"]
                        : Array.Empty<string>();
            })
            .ShouldHold();
    }

    /// <summary>The lines of a source file that are code, read from the tree.</summary>
    private static string[] CodeOf(string relativePath) =>
    [
        .. File.ReadAllLines(Path.Combine(SourceTree.RepositoryRoot, relativePath))
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))
    ];

    /// <summary>
    /// Both hosts, answer each operation with the same shape.
    /// </summary>
    /// <remarks>
    /// The rule above proves the two hosts publish the same operation names; this one proves the
    /// names mean the same thing. The distinction is not hypothetical: for as long as only the
    /// CQRS host paged, both hosts published <c>Training_GetMine</c> while one answered a bare
    /// array and the other a page envelope — and the client generated from the layered document
    /// could not deserialize the CQRS host's answer. Same names over different bodies is a parity
    /// no client can use.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0029",
        "both hosts answer the same list the same way — one operation, one shape, whichever host serves it")]
    public void BothHosts_AnswerEachOperationWithTheSameShape()
    {
        var layered = Answers(Solution.LayeredApis);
        var cqrs = Answers(Solution.CqrsApis);

        layered.Keys.Intersect(cqrs.Keys, StringComparer.Ordinal)
            .Selected("operation published by both hosts")
            .Where(operation => !layered[operation].SequenceEqual(cqrs[operation], StringComparer.Ordinal))
            .Select(operation =>
                $"'{operation}' answers [{string.Join(", ", layered[operation])}] on the layered host " +
                $"and [{string.Join(", ", cqrs[operation])}] on the CQRS one — one generated client " +
                "cannot serve both")
            .ShouldHold();
    }

    /// <summary>
    /// No action, answers a bare collection.
    /// </summary>
    [Fact]
    [ArchitectureRule("0029",
        "a collection leaves as one page of a total order, on either host — a bare array is an unbounded read")]
    public void NoAction_AnswersABareCollection() =>
        Actions
            .Selected("action")
            .SelectMany(pair => pair.Action
                .GetCustomAttributes<ProducesResponseTypeAttribute>(inherit: true)
                .Where(produces => produces.StatusCode is >= 200 and < 300 && IsBareCollection(produces.Type))
                .Select(produces => (pair.Controller, pair.Action, produces)))
            .Select(hit =>
                $"{hit.Controller.Assembly.GetName().Name}: {hit.Controller.Name}.{hit.Action.Name} " +
                $"declares {hit.produces.Type.Name} for its {hit.produces.StatusCode} — a collection " +
                "leaves as a page envelope, or the read is unbounded and grows with the data")
            .ShouldHold();

    /// <summary>
    /// Every action that serves an image, declares a file.
    /// </summary>
    /// <remarks>
    /// The three portrait actions of each host declared <c>byte[]</c>, on the belief that the
    /// document generator describes it as a binary body. It describes it as <c>format: byte</c> —
    /// base64 inside JSON — and the generated client read every portrait through its JSON
    /// deserializer. On .NET 11 <c>FileContentResult</c> is the declaration the generator renders as
    /// a file, which <c>ServedFileTransformer</c> then inlines (ADR 0104). Held on the actions rather
    /// than on the document, because the actions are where the next image endpoint will be written.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0104",
        "an action that answers an image declares a file result, so the document describes a binary body " +
        "rather than a base64 string")]
    public void EveryActionThatServesAnImage_DeclaresAFile() =>
        Actions
            .Where(pair => pair.Action.GetCustomAttributes<ProducesAttribute>(inherit: true)
                .Any(produces => produces.ContentTypes.Any(type =>
                    type.StartsWith("image/", StringComparison.Ordinal))))
            .Selected("action that serves an image")
            .SelectMany(pair => pair.Action
                .GetCustomAttributes<ProducesResponseTypeAttribute>(inherit: true)
                .Where(produces => produces.StatusCode is >= 200 and < 300
                                   && produces.Type != typeof(FileContentResult))
                .Select(produces => (pair.Controller, pair.Action, produces)))
            .Select(hit =>
                $"{hit.Controller.Assembly.GetName().Name}: {hit.Controller.Name}.{hit.Action.Name} " +
                $"serves an image and declares {hit.produces.Type.Name} for its {hit.produces.StatusCode}. " +
                "Declare FileContentResult, the result the document describes as a binary body")
            .ShouldHold();

    /// <summary>
    /// Both implementations tell clients how a competing Catalog commit fails.
    /// </summary>
    [Fact]
    [ArchitectureRule("0164",
        "Catalog writes declare a problem for a lost race, 412 on a conditional edit and 409 otherwise")]
    public void CatalogWrites_DeclareTheConflictForTheirPrecondition() =>
        Actions
            .Where(pair => pair.Controller.Name is "TrainingController" or "TrainerController" or "AdministrationController"
                || (pair.Controller.Name == "AuthController" && pair.Action.Name == "EraseAccount"))
            .Where(pair => !pair.Action.IsDefined(typeof(HttpGetAttribute), inherit: true))
            .Selected("Catalog write")
            .Select(pair => (pair.Controller, pair.Action, Status: pair.Action.GetParameters()
                .Any(parameter => string.Equals(parameter.GetCustomAttribute<FromHeaderAttribute>()?.Name,
                    "If-Match", StringComparison.OrdinalIgnoreCase)) ? 412 : 409))
            .Where(pair => !pair.Action.GetCustomAttributes<ProducesResponseTypeAttribute>(inherit: true)
                .Any(response => response.StatusCode == pair.Status && response.Type == typeof(ProblemDetails)))
            .Select(pair => $"{pair.Controller.FullName}.{pair.Action.Name} must declare a {pair.Status} ProblemDetails")
            .ShouldHold();

    /// <summary>
    /// Every action, declares what it can answer.
    /// </summary>
    [Fact]
    [ArchitectureRule("0004",
        "every action states the statuses it can answer, so the document describes the API and not a subset")]
    public void EveryAction_DeclaresWhatItCanAnswer() =>
        Actions
            .Selected("action")
            .Where(pair => !pair.Action.GetCustomAttributes<ProducesResponseTypeAttribute>(inherit: true).Any())
            .Select(pair =>
                $"{pair.Controller.Name}.{pair.Action.Name} declares no [ProducesResponseType], so the " +
                "generated client has no idea what it answers")
            .ShouldHold();

    /// <summary>
    /// Every identifier in a route, is constrained.
    /// </summary>
    [Fact]
    [ArchitectureRule("0011",
        "an identifier in a route is a Guid, and the route says so rather than finding out in the action")]
    public void EveryIdentifierInARoute_IsConstrained() =>
        Actions
            .SelectMany(pair => pair.Action
                .GetCustomAttributes<HttpMethodAttribute>(inherit: true)
                .Select(verb => verb.Template)
                .Where(template => template is not null)
                .SelectMany(template => RouteParameter.Matches(template!))
                .Select(match => (pair.Controller, pair.Action, match)))
            .Selected("route parameter")
            .Where(entry => entry.match.Groups["name"].Value.EndsWith("Id", StringComparison.OrdinalIgnoreCase)
                            && !entry.match.Groups["constraint"].Success)
            .Select(entry =>
                $"{entry.Controller.Name}.{entry.Action.Name} binds " +
                $"'{{{entry.match.Groups["name"].Value}}}' without a :guid constraint, so a caller's " +
                "typo reaches the action rather than the router")
            .ShouldHold();

    [GeneratedRegex(@"\{(?<name>\w+)(?::(?<constraint>\w+))?\}")]
    private static partial Regex RouteParameter { get; }

    /// <summary>
    /// What a host declares each of its operations answers: every
    /// <c>[ProducesResponseType]</c>, as "status → type", sorted so two hosts can be compared.
    /// </summary>
    /// <remarks>
    /// Read from the attributes rather than from the emitted documents, for the same reason
    /// <see cref="Published"/> is: this project references both hosts, so the comparison is a
    /// dictionary lookup instead of two host processes. The attributes are what the document
    /// generator reads, and <c>EveryAction_DeclaresWhatItCanAnswer</c> guarantees no action
    /// answers something they do not say.
    /// </remarks>
    private static Dictionary<string, string[]> Answers(IReadOnlyList<Assembly> stack) =>
        Controllers
            .Where(controller => stack.Contains(controller.Assembly))
            .SelectMany(controller => controller
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(action => action.GetCustomAttributes<HttpMethodAttribute>(inherit: true).Any())
                .Select(action => (Operation: OperationId(controller, action), Action: action)))
            .ToDictionary(
                pair => pair.Operation,
                pair => pair.Action
                    .GetCustomAttributes<ProducesResponseTypeAttribute>(inherit: true)
                    .Select(produces => $"{produces.StatusCode} → {produces.Type}")
                    .OrderBy(answer => answer, StringComparer.Ordinal)
                    .ToArray(),
                StringComparer.Ordinal);

    /// <summary>
    /// Whether a declared answer is a collection with no envelope around it.
    /// </summary>
    /// <remarks>
    /// <c>byte[]</c> is exempt: an array of bytes is one resource's body — the photo — not a list
    /// of resources that grows with the data, and no page envelope could serve it.
    /// </remarks>
    private static bool IsBareCollection(Type type) =>
        (type.IsArray && type != typeof(byte[]))
        || (type.IsGenericType && type.GetGenericTypeDefinition() is var definition
            && (definition == typeof(List<>)
                || definition == typeof(IEnumerable<>)
                || definition == typeof(ICollection<>)
                || definition == typeof(IReadOnlyCollection<>)
                || definition == typeof(IReadOnlyList<>)));

    /// <summary>The operation identifiers one host publishes.</summary>
    private static IEnumerable<string> Published(IReadOnlyList<Assembly> stack) =>
        Controllers
            .Where(controller => stack.Contains(controller.Assembly))
            .SelectMany(controller => controller
                .GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(action => action.GetCustomAttributes<HttpMethodAttribute>(inherit: true).Any())
                .Select(action => OperationId(controller, action)))
            .Distinct(StringComparer.Ordinal);

    /// <summary>
    /// The operation identifier the document will carry, derived the way the transformer derives it.
    /// </summary>
    /// <remarks>
    /// <c>OperationIdTransformer</c> writes <c>{ControllerName}_{ActionName}</c> from MVC's own
    /// names, and MVC strips the <c>Async</c> suffix before it gets there — which is why the
    /// document says <c>Trainer_GetCurrent</c> for a method called <c>GetCurrentAsync</c>.
    /// </remarks>
    private static string OperationId(Type controller, MethodInfo action)
    {
        var controllerName = controller.Name.EndsWith("Controller", StringComparison.Ordinal)
            ? controller.Name[..^"Controller".Length]
            : controller.Name;

        var actionName = action.Name.EndsWith("Async", StringComparison.Ordinal)
            ? action.Name[..^"Async".Length]
            : action.Name;

        return $"{controllerName}_{actionName}";
    }

    /// <summary>
    /// Every identifier an action takes, is refused empty.
    /// </summary>
    /// <remarks>
    /// Unannotated, the value travels to <c>EntityId.Create</c>, which refuses the empty one by
    /// throwing — a 500 on the layered host, where no validation pipeline stands in the way, against
    /// the 400 the CQRS host answered for the same request. <c>[NotEmptyIdentifier]</c> is answered
    /// at model binding by <c>[ApiController]</c>, with the <c>ValidationProblemDetails</c> this API
    /// already answers everywhere else, and it is answered identically on both hosts because both
    /// carry the annotation (ADR 0046).
    /// <para>
    /// The annotation sits on the parameter rather than on a route contract of its own, and that was
    /// measured rather than assumed: a complex <c>[FromRoute]</c> model emits its property's
    /// description onto the operation's <em>request body</em> whenever the action also carries one,
    /// which put "The training being addressed" on the body of <c>PUT /Training/{trainingId}</c> in
    /// the published document. Reordering the parameters did not move it. A contract that lies about
    /// the payload is worse than a parameter that carries its own guard.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0046",
        "an identifier a caller supplies carries the annotation that refuses the empty one, where the client " +
        "reads it and the boundary answers it")]
    public void EveryIdentifierAnActionTakes_IsRefusedEmpty() =>
        Actions
            .SelectMany(entry => entry.Action.GetParameters()
                .Select(parameter => (entry.Controller, entry.Action, Parameter: parameter)))
            .Selected("action parameter")
            .Where(entry => entry.Parameter.ParameterType == typeof(Guid)
                && !entry.Parameter.IsDefined(typeof(NotEmptyIdentifierAttribute), inherit: true))
            .Select(entry =>
                $"{entry.Controller.Name}.{entry.Action.Name} takes '{entry.Parameter.Name}' as an " +
                "unguarded Guid. Guid.Empty then reaches EntityId.Create, which throws — a 500 where " +
                "the caller deserves a 400. Mark it [NotEmptyIdentifier]")
            .ShouldHold();

    /// <summary>
    /// No contract, marks an identifier required.
    /// </summary>
    /// <remarks>
    /// <see cref="System.ComponentModel.DataAnnotations.RequiredAttribute"/> on a non-nullable
    /// <see cref="Guid"/> is satisfied by <see cref="Guid.Empty"/> — the value is always present, so
    /// the annotation refuses nothing while reading exactly like a guard. This is not hypothetical:
    /// <c>TransferTrainingHttpRequest.RecipientTrainerId</c> carried it, and the contract's own
    /// remark claimed it "only refuses a message with no recipient at all" (ADR 0046).
    /// </remarks>
    [Fact]
    [ArchitectureRule("0046",
        "a non-nullable Guid never carries [Required] in a contract: there the annotation refuses nothing " +
        "and reads as a guard")]
    public void NoContract_MarksAnIdentifierRequired() =>
        Solution.ApiLibraries.DeclaredTypes()
            .Where(IsHttpContract)
            .SelectMany(contract => contract
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(property => (Contract: contract, Property: property)))
            .Selected("contract property")
            .Where(entry => entry.Property.PropertyType == typeof(Guid)
                && entry.Property.IsDefined(typeof(RequiredAttribute), inherit: true))
            .Select(entry =>
                $"{entry.Contract.Name}.{entry.Property.Name} is a non-nullable Guid marked [Required], " +
                "which Guid.Empty satisfies. Use [NotEmptyIdentifier], which refuses what this one only " +
                "appears to")
            .ShouldHold();

    /// <summary>
    /// Every state a published response can report, carries its reason.
    /// </summary>
    /// <remarks>
    /// The boundary half of <c>EveryReasonedState_IsWrittenWithItsReason</c>. That rule holds the
    /// pairing where the state is written, on the aggregate; this one holds it where the state is
    /// read, on the contract the decision's subject actually opens. A sanction the domain records
    /// with its reason and the API publishes without one is a mute sanction all the same — the
    /// person it lands on cannot tell the difference (ADR 0057).
    /// <para>
    /// Both directions, because each fails differently. A state without a reason is a decision
    /// nobody can account for; a reason without a state is a field whose meaning depends on knowing,
    /// from somewhere else, when it is filled in.
    /// </para>
    /// <para>
    /// Paired by name rather than by count, because the name says which state a reason explains —
    /// which is why the withheld and the suspended vocabularies never merged into one
    /// <c>Reason</c> (ADR 0015).
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0057",
        "a trainer's own surface reports every state it can be in, with the reason for it")]
    public void EveryStateAResponseReports_CarriesItsReason() =>
        Solution.ApiLibraries
            .DeclaredTypes()
            .Where(type => type.Name.EndsWith("HttpResponse", StringComparison.Ordinal))
            .Where(type => !StatesTheirReaderChose.Contains(type.Name, StringComparer.Ordinal))
            .Selected("published response")
            .SelectMany(ReasonedStateViolations)
            .ShouldHold();

    /// <summary>
    /// The responses whose states and reasons are not a decision somebody else made about their
    /// reader, exempt by name.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The record is about a state somebody else decided: a suspension, a withholding. A session
    /// is a draft because its trainer started it and published because they published it, and it
    /// is read by nobody but that trainer. It can be canceled by the system too — its training or
    /// its trainer withdrawn, its minimum not reached — and then it does carry the reason: in
    /// <c>Cancellation</c>, whose <c>Cause</c> says who decided and why. That member is named for
    /// the state it explains rather than ending in <c>Reason</c>, which is the one pairing this
    /// rule reads by name, so the response stays on this list with its reason published.
    /// </para>
    /// <para>
    /// A reschedule's <c>Reason</c> is not a state's: it is the category the trainer chose when they
    /// moved the occurrence, <c>Planned</c> or <c>Unforeseen</c>, an event in a history only that
    /// trainer reads. A change of venue's is the sentence its organizer wrote when they moved one
    /// occurrence, in a history only organizers read (ADR 0195).
    /// </para>
    /// <para>
    /// An enrollment is confirmed because its participant enrolled and withdrawn because they
    /// withdrew, and it is read by nobody but that participant. The one withdrawal they do not
    /// choose follows the erasure of their account, after which there is nobody left to read it
    /// (ADR 0127). A state somebody else decides — a session canceled under its participants —
    /// arrives with its cause, and takes the enrollment off this list.
    /// </para>
    /// <para>
    /// That cause arrived with ADR 0128, on the session a participant reads beside their enrollment:
    /// <c>EnrollmentSessionHttpResponse</c> publishes the session's status with its
    /// <c>CancellationCause</c> — the same words a canceled session carries for its trainer, named
    /// for the state they explain as the session's own response names them — so it joins this list
    /// for the reason <c>TrainingSessionHttpResponse</c> is on it, its reason published.
    /// </para>
    /// <para>
    /// A make-up is requested, confirmed or given up by the participant who reads it. A trainer who has no
    /// equivalent class refuses without a motive, because the model collects none (ADR 0200).
    /// </para>
    /// <para>
    /// The reason of a room closure is the sentence the administration wrote when it closed the room, and only
    /// the administration reads it (ADR 0205).
    /// </para>
    /// <para>
    /// A reported comment is read by the administration alone, which decides about it, and its <c>Ground</c> says why
    /// it was reported. The reason of a search is the sentence the administrator who searched wrote (ADR 0222).
    /// </para>
    /// </remarks>
    private static readonly string[] StatesTheirReaderChose =
    [
        "TrainingSessionHttpResponse",
        "OccurrenceRescheduleHttpResponse",
        "VenueChangeHttpResponse",
        "EnrollmentHttpResponse",
        "EnrollmentSessionHttpResponse",
        "MakeUpHttpResponse",
        "MakeUpRequestHttpResponse",
        "RoomClosureHttpResponse",
        "CommentReportHttpResponse",
        "AuthorSearchHttpResponse"
    ];

    /// <summary>The two ways the pairing breaks, stated apart because they read differently.</summary>
    private static IEnumerable<string> ReasonedStateViolations(Type response)
    {
        var members = response.GetProperties(BindingFlags.Public | BindingFlags.Instance);

        var hasStatus = members.Any(member => member.Name == "Status");

        var reasons = members
            .Where(member => member.Name.EndsWith("Reason", StringComparison.Ordinal))
            .Select(member => member.Name)
            .ToList();

        if (hasStatus && reasons.Count == 0)
        {
            yield return $"{response.Name} publishes a Status and no reason for it. A caller reading " +
                "a state they did not choose has no account of it, which is the mute sanction " +
                "ADR 0057 closes";
        }

        if (!hasStatus && reasons.Count > 0)
        {
            yield return $"{response.Name} publishes {string.Join(" and ", reasons)} and no Status. " +
                "A reason belongs beside the state that gives it meaning (ADR 0052), on the boundary " +
                "as much as on the aggregate";
        }
    }

    /// <summary>
    /// Every mapping to a published contract, assigns every member of it.
    /// </summary>
    /// <remarks>
    /// The defect this exists for happened twice in eight pull requests, and silently both times: a
    /// member was added to a read model and to the contract beside it, and the translation between
    /// them compiled without copying it. **A member that is not <c>required</c> is not missed by an
    /// object initializer** — so the compiler is content, the tests pass, and the API serves a
    /// <see langword="null"/> on the column the change existed to add.
    /// <para>
    /// Fill the source with nondefault values, execute the mapping and identify each
    /// member left at its default. This also covers a mapping built with a constructor
    /// or a helper instead of an object initializer.
    /// </para>
    /// <para>
    /// Discover translations by signature in each API library. The common library still has
    /// the outbox mapping, so checking the population only once hid the loss of both contexts.
    /// The trainer carries a second argument for email verification. Some responses, like
    /// the session roster, are only ever mapped as a list.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0058",
        "a translation to a published contract is total: a member the mapping forgets is a null the " +
        "API serves and nobody asked for")]
    public void EveryMappingToAPublishedContract_AssignsEveryMember() =>
        Solution.ApiLibraries
            .SelectMany(library => library.DeclaredTypes()
                .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
                .Where(IsATranslationToAContract)
                .Selected($"translation to a published contract in {library.GetName().Name}"))
            .SelectMany(UnassignedMembers)
            .ShouldHold();

    private static bool IsATranslationToAContract(MethodInfo method) =>
        ElementOrSelf(method.ReturnType).Name.EndsWith("HttpResponse", StringComparison.Ordinal)
        && method.GetParameters().Any(parameter =>
            ElementOrSelf(parameter.ParameterType).Name.EndsWith("Dto", StringComparison.Ordinal));

    private static Type ElementOrSelf(Type type) =>
        type.IsGenericType && ListLike.Contains(type.GetGenericTypeDefinition())
            ? type.GetGenericArguments()[0]
            : type;

    private static IEnumerable<string> UnassignedMembers(MethodInfo translation)
    {
        var parameters = translation.GetParameters();
        var arguments = parameters.Select(parameter => SomethingUnlike(parameter.ParameterType)).ToArray();
        var published = translation.Invoke(obj: null, arguments);
        var source = string.Join(", ", parameters.Select(parameter => ElementOrSelf(parameter.ParameterType).Name));

        return UntouchedPaths(published, ElementOrSelf(translation.ReturnType).Name)
            .Select(path => $"{translation.DeclaringType!.Name}.{translation.Name}({source}) leaves " +
                $"{path} at its default despite a fully populated source (ADR 0058)");
    }

    /// <summary>
    /// Follow nested contracts, including those built inline for an occurrence or a roster entry.
    /// </summary>
    private static IEnumerable<string> UntouchedPaths(object? value, string path)
    {
        if (value is null or "")
        {
            return [path];
        }

        if (value is string)
        {
            return [];
        }

        if (value.GetType().IsValueType)
        {
            return value.Equals(Activator.CreateInstance(value.GetType())) ? [path] : [];
        }

        if (value is System.Collections.IEnumerable items)
        {
            var elements = items.Cast<object?>().ToArray();
            return elements.Length == 0
                ? [path]
                : elements.SelectMany((item, index) => UntouchedPaths(item, $"{path}[{index}]"));
        }

        return value.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .SelectMany(member => UntouchedPaths(member.GetValue(value), $"{path}.{member.Name}"));
    }

    /// <summary>
    /// An instance whose every member is something no mapping could have produced by accident.
    /// </summary>
    /// <remarks>
    /// Uninitialised rather than constructed, because a read model's members are <c>required</c> and
    /// <c>init</c>: the first refuses an object initializer this cannot write, and the second is
    /// settable by reflection all the same.
    /// </remarks>
    private static object Filled(Type readModel)
    {
        var instance = RuntimeHelpers.GetUninitializedObject(readModel);

        foreach (var member in readModel.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(member => member.CanWrite))
        {
            member.SetValue(instance, SomethingUnlike(member.PropertyType));
        }

        return instance;
    }

    /// <summary>The generic shapes a published list may be declared as.</summary>
    private static readonly Type[] ListLike =
    [
        typeof(List<>),
        typeof(IReadOnlyList<>),
        typeof(IReadOnlyCollection<>),
        typeof(ICollection<>),
        typeof(IEnumerable<>)
    ];

    private static object SomethingUnlike(Type type)
    {
        var bare = Nullable.GetUnderlyingType(type) ?? type;

        if (bare == typeof(string))
        {
            return "a value no default would produce";
        }

        if (bare == typeof(Guid))
        {
            return Guid.Parse("11111111-1111-1111-1111-111111111111");
        }

        if (bare == typeof(byte[]))
        {
            return new byte[] { 1 };
        }

        // A date, because default(DateTime) is what an unassigned one looks like and the arithmetic
        // conversion below cannot produce one. The first contract to carry a date is ADR 0061's,
        // and the rule could not fill it — it threw rather than reporting, which is a rule that
        // stops checking the moment it meets a member type nobody had used yet.
        if (bare == typeof(DateTime))
        {
            return new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        }

        if (bare == typeof(DateOnly))
        {
            return new DateOnly(2001, 2, 3);
        }

        if (bare == typeof(DateTimeOffset))
        {
            return new DateTimeOffset(2001, 2, 3, 4, 5, 6, TimeSpan.Zero);
        }

        // A list, however it is declared. A contract may publish one as List<T> or behind one of the
        // read-only interfaces, and both are checked by UntouchedPaths — so both have to be
        // fillable, or a member declared the second way is silently exempt from the rule.
        if (bare.IsGenericType && ListLike.Contains(bare.GetGenericTypeDefinition()))
        {
            var list = (System.Collections.IList)Activator.CreateInstance(
                typeof(List<>).MakeGenericType(bare.GetGenericArguments()[0]))!;
            list.Add(SomethingUnlike(bare.GetGenericArguments()[0]));

            return list;
        }

        // A page inside a read model, which the public reviews were the first to carry (ADR 0223). The second page of
        // three, so that neither the next one nor the previous one reads as a default.
        if (bare.IsGenericType && bare.GetGenericTypeDefinition() == typeof(PagedResult<>))
        {
            return Activator.CreateInstance(
                bare, SomethingUnlike(typeof(IReadOnlyList<>).MakeGenericType(bare.GetGenericArguments())), 2, 1, 3)!;
        }

        // A read model inside a read model, which the profile's list of trainings was the first to
        // carry. Filled recursively, for the date's reason above: a builder that throws on a
        // member type nobody had used yet is a rule that stops checking the moment the API grows.
        // Participant history nests the account holder's name for both the participant and the author.
        if (bare == typeof(AccountHolderName) || (bare.IsClass && bare.Name.EndsWith("Dto", StringComparison.Ordinal)))
        {
            return Filled(bare);
        }

        return bare == typeof(bool) ? true : Convert.ChangeType(1, bare, CultureInfo.InvariantCulture);
    }

    private static bool IsHttpContract(Type type)
    {
        var candidates = type.IsGenericType
            ? new[] { type }.Concat(type.GetGenericArguments())
            : [type];

        return candidates.Any(candidate => IsNamedForTheBoundary(candidate.Name));
    }
}
