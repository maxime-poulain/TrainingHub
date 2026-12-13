using System.Text.RegularExpressions;
using TrainingHub.Architecture.Tests.Framework;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What the solution's project files declare, against what the README says they declare.
/// </summary>
/// <remarks>
/// These rules read MSBuild, not metadata, for two reasons. Three projects — DDD.Catalog.Domain,
/// DDD.Catalog.Infrastructure and DDDWithCqrs.Catalog.Domain — hold no source file on purpose, so they compile to
/// assemblies with nothing in them and a type scanner has nothing to say about them; their entire
/// contribution to the architecture is an edge in this graph. And the compiler prunes a project
/// reference no type happens to use, so a layering mistake can be invisible in the build output
/// while sitting in plain sight in the csproj.
/// </remarks>
public sealed partial class ProjectGraphRules
{
    /// <summary>
    /// The diagram, describes exactly the edges the projects declare.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#project-dependency-graph",
        "the diagram is the graph: every edge the projects declare is drawn, and every edge drawn exists")]
    public void TheDiagram_DescribesExactlyTheEdgesTheProjectsDeclare()
    {
        // The diagram is about the product, so the comparison is too: a test project referencing
        // half the solution is not an architectural fact, and drawing it would bury the graph that
        // matters under the graph that does not.
        var underSrc = ProjectGraph.Projects
            .Where(project => project.RelativePath.StartsWith("src/", StringComparison.Ordinal))
            .Select(project => project.Name)
            .ToHashSet(StringComparer.Ordinal);

        var declared = ProjectGraph.Edges
            .Where(edge => underSrc.Contains(edge.From))
            .Select(edge => $"{edge.From} -> {edge.To}")
            .ToHashSet(StringComparer.Ordinal);

        var drawn = MermaidGraph.Edges.Selected("edge in the README diagram");

        var violations = drawn
            .Where(edge => !declared.Contains(edge))
            .Select(edge => $"the README draws '{edge}', which no project file declares")
            .Concat(declared
                .Where(edge => !drawn.Contains(edge))
                .Select(edge => $"'{edge}' is declared by a project file and missing from the README diagram"));

        violations.ShouldHold();
    }

    /// <summary>
    /// The domain, references the kernel and nothing else.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "the domain references exactly one project — the shared kernel — and nothing else")]
    public void TheDomain_ReferencesTheKernelAndNothingElse() =>
        ProjectGraph.Project("TrainingHub.Shared.Catalog.Domain").ProjectReferences
            .Selected("reference on the domain project")
            .Where(reference => reference != "TrainingHub.Shared")
            .Select(reference => $"TrainingHub.Shared.Catalog.Domain references '{reference}'")
            .ShouldHold();

    /// <summary>
    /// The kernel, references no project.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "the kernel is the root of the graph: it references no project of this solution")]
    public void TheKernel_ReferencesNoProject() =>
        ProjectGraph.Project("TrainingHub.Shared").ProjectReferences
            .Select(reference => $"the kernel references '{reference}', so it is no longer the root of anything")
            .ShouldHold();

    /// <summary>
    /// No application layer, references infrastructure or a host.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "an application layer never reaches outward: not to infrastructure, not to a host")]
    public void NoApplicationLayer_ReferencesInfrastructureOrAHost() =>
        ProjectGraph.Projects
            .Where(project => project.Name.EndsWith(".Application", StringComparison.Ordinal))
            .Selected("application project")
            .SelectMany(project => project.ProjectReferences
                .Where(reference => reference.EndsWith(".Infrastructure", StringComparison.Ordinal)
                                    || reference.EndsWith(".Api", StringComparison.Ordinal)
                                    || reference.EndsWith(".Host", StringComparison.Ordinal))
                .Select(reference => $"{project.Name} references '{reference}'"))
            .ShouldHold();

    /// <summary>
    /// Neither stack, references the other.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#what-this-project-is",
        "the two stacks are a comparison, so neither may lean on the other")]
    public void NeitherStack_ReferencesTheOther() =>
        ProjectGraph.Projects
            .Selected("project")
            .SelectMany(project => project.ProjectReferences
                .Where(reference =>
                    (project.BelongsTo("DDD") && reference.StartsWith("TrainingHub.DDDWithCqrs.", StringComparison.Ordinal))
                    || (project.BelongsTo("DDDWithCqrs") && reference.StartsWith("TrainingHub.DDD.", StringComparison.Ordinal)))
                .Select(reference => $"{project.Name} references '{reference}', across the two stacks"))
            .ShouldHold();

    /// <summary>
    /// No project that names no context, references one.
    /// </summary>
    /// <remarks>
    /// The point of moving the outbox, the mail relay and the Identity store out of the Catalog's
    /// projects is that a second context can load them without loading the Catalog. One reference
    /// from a shared layer back to a context undoes that for every context at once, and compiles
    /// without a word — which is why the edge is refused rather than reviewed.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0109",
        "a project that names no bounded context references none: the kernel and the shared layers stay loadable by every context")]
    public void NoGenericSharedProject_ReferencesABoundedContext() =>
        ProjectGraph.Projects
            .Where(project => project.Name == "TrainingHub.Shared" || project.IsContextLessSharedLayer)
            .Selected("project of the Shared stack that names no context")
            .SelectMany(project => project.ProjectReferences
                .Select(reference => ProjectGraph.Projects.SingleOrDefault(candidate => candidate.Name == reference))
                .Where(reference => reference?.Context is not null)
                .Select(reference =>
                    $"{project.Name} references {reference!.Name}, a project of the {reference.Context} context. " +
                    "What no context owns must be loadable by each of them, so it references none (ADR 0109)"))
            .ShouldHold();

    /// <summary>
    /// No bounded context, references another.
    /// </summary>
    /// <remarks>
    /// A context names a neighbor's aggregate by an identifier and hears of it through the published
    /// facts. A project reference is the one way around both, and it is silent: the neighbor's model
    /// becomes reachable from every file of the project that took the reference. Read from the
    /// names, so the rule needs no list to keep — a project of a context may reference its own
    /// context, the shared layers, the kernel and the projects that name no stack.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0109",
        "one bounded context never references another: a project of a context references its own context, the shared layers and the kernel")]
    public void NoBoundedContext_ReferencesAnother() =>
        ProjectGraph.Projects
            .Where(project => project.Context is not null)
            .Selected("project that names a bounded context")
            .SelectMany(project => project.ProjectReferences
                .Select(reference => (Name: reference, Context: ContextNamedBy(reference)))
                .Where(reference => reference.Context is not null && reference.Context != project.Context)
                .Select(reference =>
                    $"{project.Name} belongs to the {project.Context} context and references {reference.Name}, " +
                    $"which belongs to {reference.Context}. One context never references another (ADR 0109)"))
            .ShouldHold();

    /// <summary>
    /// The context a referenced project names — read from the name alone, so a reference to a
    /// project this solution does not hold yet is still judged.
    /// </summary>
    private static string? ContextNamedBy(string projectName) =>
        new ProjectFile(projectName, string.Empty, null, [], [], [], new Dictionary<string, string>()).Context;

    /// <summary>
    /// The graph, has no cycle.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#project-dependency-graph",
        "the graph is a directed acyclic graph, as any build order requires")]
    public void TheGraph_HasNoCycle() =>
        ProjectGraph.Projects
            .Selected("project")
            .Where(project => ProjectGraph.Closure(project.Name).Contains(project.Name))
            .Select(project => $"{project.Name} can reach itself by following references")
            .ShouldHold();

    /// <summary>
    /// Only the shared api layer, carries the web framework reference.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#the-dependency-rule",
        "persistence carries no ASP.NET Core framework reference; only the shared API layer does")]
    public void OnlyTheSharedApiLayer_CarriesTheWebFrameworkReference() =>
        ProjectGraph.Projects
            .Where(project => project.Name != "TrainingHub.Shared.Api")
            .Selected("project outside the shared API layer")
            .Where(project => project.FrameworkReferences.Contains("Microsoft.AspNetCore.App"))
            // The API library of a bounded context asks for it by name too, since ADR 0110 made it
            // a class library: it holds controllers, and the library SDK does not bring the
            // framework. The Blazor pair gets it from its SDK, which is a different thing: this
            // rule is about a library beneath the HTTP boundary asking for the whole web framework.
            .Where(project => !project.Name.EndsWith(".Api", StringComparison.Ordinal)
                              && !project.Name.StartsWith("TrainingHub.Blazor", StringComparison.Ordinal)
                              && !project.Name.StartsWith("TrainingHub.Architecture", StringComparison.Ordinal))
            .Select(project => $"{project.RelativePath} asks for Microsoft.AspNetCore.App by name")
            .ShouldHold();

    /// <summary>
    /// No project, pins its own package version.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#repository-conventions",
        "package versions live in Directory.Packages.props, and nowhere else")]
    public void NoProject_PinsItsOwnPackageVersion() =>
        ProjectGraph.Projects
            .SelectMany(project => project.PackageReferences.Select(package => (project, package)))
            .Selected("package reference")
            .Where(pair => pair.package.Version is not null)
            .Select(pair =>
                $"{pair.project.RelativePath} pins {pair.package.Name} at {pair.package.Version} " +
                "instead of leaving the version to central management")
            .ShouldHold();

    /// <summary>
    /// The generated client, depends on nothing.
    /// </summary>
    [Fact]
    [ArchitectureRule("0008",
        "the generated client is generated: it holds one file and depends on nothing")]
    public void TheGeneratedClient_DependsOnNothing()
    {
        var client = ProjectGraph.Project("TrainingHub.GeneratedClients");

        client.ProjectReferences
            .Select(reference => $"the generated client references the project '{reference}'")
            .Concat(client.PackageReferences
                .Select(package => $"the generated client references the package '{package.Name}'"))
            .ShouldHold();
    }

    /// <summary>
    /// No project, brings back a second open api generator.
    /// </summary>
    [Fact]
    [ArchitectureRule("0006",
        "the document comes from the framework's own generator, and from no second one")]
    public void NoProject_BringsBackASecondOpenApiGenerator()
    {
        string[] displaced = ["NSwag.MSBuild", "NSwag.AspNetCore", "Swashbuckle.AspNetCore"];

        ProjectGraph.Projects
            .SelectMany(project => project.PackageReferences.Select(package => (project, package)))
            .Selected("package reference")
            .Where(pair => displaced.Contains(pair.package.Name, StringComparer.Ordinal))
            .Select(pair =>
                $"{pair.project.RelativePath} references {pair.package.Name}. The document is produced " +
                "by Microsoft.AspNetCore.OpenApi; a second generator means two descriptions of one API, " +
                "and the client is generated from whichever one the script happened to read")
            .ShouldHold();
    }

    /// <summary>
    /// Every project, targets the same framework.
    /// </summary>
    /// <remarks>
    /// One framework rather than a rule about which projects may span two, because the second one
    /// was never decided — it was inherited, and it billed the repository in four currencies: a
    /// package version overridden for one project because the central pin followed the island, a
    /// runtime a developer had to install beside the SDK the README asks for, a host that built
    /// and then refused to start, and a sealing rule that could not see two of its own classes.
    /// See ADR 0076.
    /// <para>
    /// Written against the literal rather than against the majority: a solution that drifted onto
    /// two frameworks would still satisfy "they all agree with whichever is commonest", which is
    /// the failure this replaces.
    /// </para>
    /// <para>
    /// The literal is also where a later record moves the framework: ADR 0098 took it from
    /// <c>net10.0</c> to <c>net11.0</c> by changing the one constant below, and the rule that
    /// follows this one is what says where else the same version has to be written.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0076",
        "one target framework for the whole solution: a second one is an island, and it is paid " +
        "for in overrides, in a runtime nobody was told to install, and in what a rule cannot see")]
    [ArchitectureRule("0098",
        "every project of this solution targets net11.0: the one framework stands, and it moves")]
    public void EveryProject_TargetsTheSameFramework() =>
        ProjectGraph.Projects
            .Where(project => project.TargetFramework is not null)
            .Selected("project declaring a target framework")
            .Where(project => project.TargetFramework != Framework)
            .Select(project =>
                $"{project.RelativePath} targets {project.TargetFramework} where the rest of the " +
                $"solution targets {Framework}. A second framework is an island: the packages it " +
                "pins diverge, the runtime it needs is one more thing to install, and a project on " +
                "the far side of it cannot be referenced by one on this side (ADR 0076)")
            .ShouldHold();

    /// <summary>The one framework this solution targets.</summary>
    private const string Framework = "net11.0";

    /// <summary>
    /// Every place that names the framework, names the one the projects target.
    /// </summary>
    /// <remarks>
    /// A project file is not the only place the version is written. Each Dockerfile names it twice
    /// — the SDK image that builds and the runtime image that runs — each workflow names the SDK
    /// it installs, and the client generator is told which runtime to load. None of them is read
    /// by MSBuild, so the rule above cannot see them, and each one left behind fails somewhere
    /// else: a workflow installing the previous SDK stops at the first restore, an image built
    /// from it stops inside <c>docker build</c>, and a runtime image one release behind builds
    /// green and refuses to start. See ADR 0098.
    /// <para>
    /// Derived from the constant above rather than written beside it, so moving the framework is
    /// one line here and this rule lists every other line it owes. Each of the three populations
    /// is asserted non-empty on its own: a Dockerfile that stopped naming its base image the way
    /// this reads it would otherwise drop out of the rule in silence, behind the other two.
    /// </para>
    /// </remarks>
    [Fact]
    [ArchitectureRule("0098",
        "the version is written in the images, the workflows and the client generator as well, " +
        "and all of them move with the projects")]
    public void EveryPlaceThatNamesTheFramework_NamesTheOneTheProjectsTarget()
    {
        var version = Framework["net".Length..];

        FrameworkMention[] mentions =
        [
            .. Mentions(Dockerfiles(), BaseImage, expected: version)
                .Selected("base image a Dockerfile builds from"),
            .. Mentions(Workflows(), InstalledSdk, expected: $"{version}.x")
                .Selected("SDK a workflow installs"),
            .. Mentions([GeneratorSettings], GeneratorRuntime,
                    expected: $"Net{version.Replace(".", string.Empty, StringComparison.Ordinal)}")
                .Selected("runtime the client generator is told to load"),
        ];

        mentions
            .Where(mention => !mention.Found.Equals(mention.Expected, StringComparison.Ordinal))
            .Select(mention =>
                $"{mention.File} names '{mention.Found}' where the projects target {Framework}, " +
                $"which is written '{mention.Expected}' there. The version is one decision written " +
                "in several places, and the place left behind fails far from this line — at a " +
                "restore, inside an image build, or when a container starts (ADR 0098)")
            .ShouldHold();
    }

    /// <summary>A version written outside a project file: where, what, and what it should say.</summary>
    private sealed record FrameworkMention(string File, string Found, string Expected);

    /// <summary>The settings the client generator runs from.</summary>
    private static string GeneratorSettings { get; } =
        Path.Combine(SourceTree.RepositoryRoot, "generator.nswag");

    /// <summary>A stage built from one of the framework's own images, and the tag it asks for.</summary>
    [GeneratedRegex(@"^FROM\s+mcr\.microsoft\.com/dotnet/(?:sdk|aspnet|runtime):(?<version>\S+)")]
    private static partial Regex BaseImage { get; }

    /// <summary>The SDK a workflow asks <c>actions/setup-dotnet</c> for.</summary>
    [GeneratedRegex(@"^\s*dotnet-version:\s*'(?<version>[^']+)'")]
    private static partial Regex InstalledSdk { get; }

    /// <summary>The runtime NSwag is told to load the generator on.</summary>
    [GeneratedRegex(@"^\s*""runtime"":\s*""(?<version>[^""]+)""")]
    private static partial Regex GeneratorRuntime { get; }

    private static IEnumerable<string> Dockerfiles() =>
        SourceTree.AllFiles.Where(file =>
            Path.GetFileName(file).Equals("Dockerfile", StringComparison.Ordinal));

    private static IEnumerable<string> Workflows() =>
        Directory.EnumerateFiles(
            Path.Combine(SourceTree.RepositoryRoot, ".github", "workflows"), "*.yml");

    /// <summary>Every line of the given files that names a version the given way.</summary>
    private static IEnumerable<FrameworkMention> Mentions(
        IEnumerable<string> files, Regex naming, string expected) =>
        files.SelectMany(file => SourceTree.ReadLines(file)
            .Select(line => naming.Match(line))
            .Where(match => match.Success)
            .Select(match => new FrameworkMention(
                SourceTree.Relative(file), match.Groups["version"].Value, expected)));

    /// <summary>
    /// Every test project, declares whether it is one.
    /// </summary>
    [Fact]
    [ArchitectureRule("README#testing",
        "the shared kit is not a test project, and every real suite says that it is")]
    public void EveryTestProject_DeclaresWhetherItIsOne() =>
        ProjectGraph.Projects
            .Where(project => project.RelativePath.StartsWith("tests/", StringComparison.Ordinal))
            .Selected("project under tests/")
            .Where(project => !project.Properties.ContainsKey("IsTestProject"))
            .Select(project =>
                $"{project.RelativePath} declares no IsTestProject. Left unset, VSTest tries to run " +
                "the assembly and aborts the run when it holds no tests")
            .ShouldHold();
}

/// <summary>
/// The README's dependency diagram, parsed.
/// </summary>
/// <remarks>
/// Mermaid declares a node as <c>Alias["Label"]</c> and an edge as <c>Alias --&gt; Alias</c>. The
/// labels are written short — <c>Shared.Catalog.Domain</c>, not <c>TrainingHub.Shared.Catalog.Domain</c> — so the
/// prefix every project name carries is put back before comparing.
/// </remarks>
internal static partial class MermaidGraph
{
    [GeneratedRegex(@"^\s*(?<alias>\w+)\[""(?<label>[^""]+)""\]")]
    private static partial Regex Node { get; }

    [GeneratedRegex(@"^\s*(?<from>\w+)\s*-->\s*(?<to>\w+)\s*$")]
    private static partial Regex Edge { get; }

    /// <summary>The drawn edges, as "&lt;project&gt; -&gt; &lt;project&gt;".</summary>
    public static IReadOnlySet<string> Edges { get; } = Read();

    private static IReadOnlySet<string> Read()
    {
        var lines = SourceTree.ReadLines(Path.Combine(SourceTree.RepositoryRoot, "README.md"));

        var block = lines
            .SkipWhile(line => !line.Contains("### Project dependency graph", StringComparison.Ordinal))
            .Skip(1)
            .SkipWhile(line => !line.StartsWith("```mermaid", StringComparison.Ordinal))
            .Skip(1)
            .TakeWhile(line => !line.StartsWith("```", StringComparison.Ordinal))
            .ToArray();

        var aliases = block
            .Select(line => Node.Match(line))
            .Where(match => match.Success)
            .ToDictionary(
                match => match.Groups["alias"].Value,
                match => Qualify(match.Groups["label"].Value),
                StringComparer.Ordinal);

        return block
            .Select(line => Edge.Match(line))
            .Where(match => match.Success)
            .Select(match => $"{aliases[match.Groups["from"].Value]} -> {aliases[match.Groups["to"].Value]}")
            .ToHashSet(StringComparer.Ordinal);
    }

    private static string Qualify(string label) =>
        label.StartsWith("TrainingHub.", StringComparison.Ordinal) ? label : $"TrainingHub.{label}";
}
