using TrainingHub.Architecture.Tests.Framework;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// One process per stack, started by a host that assembles the bounded contexts and belongs to
/// none of them.
/// </summary>
/// <remarks>
/// Until ADR 0110 the Catalog's API project of each stack was the process: it held the
/// controllers, <c>Program.cs</c>, the settings and the image. A second bounded context could then
/// only be served by a second process per stack, or by an API project of the Catalog that
/// referenced Scheduling — the edge ADR 0109 refuses. The host is what removes the choice.
/// <para>
/// Four statements, read from the project files and from the two <c>Program.cs</c>, because a
/// composition root is top-level-statement code reflection cannot see. Each fails without the
/// others: an API library that turns back into a process, a host that reaches beneath a module, a
/// module the host forgot, and a host that starts registering a module's services itself.
/// </para>
/// </remarks>
public sealed class ModuleCompositionRules
{
    /// <summary>The marker of a project somebody starts, as its project file states it.</summary>
    private const string WebSdk = "Sdk=\"Microsoft.NET.Sdk.Web\"";

    /// <summary>
    /// Only the host of a stack, starts a process.
    /// </summary>
    [Fact]
    [ArchitectureRule("0110",
        "the host is the one executable of its stack: no other project of the stack declares the web SDK or holds a Program.cs")]
    public void OnlyTheHostOfAStack_StartsAProcess() =>
        ProjectGraph.Projects
            .Where(project => ProjectFile.HostedStacks.Any(project.BelongsTo) && !project.IsStackHost)
            .Selected("project of a hosted stack that is not its host")
            .Where(project => SourceOf(project).Contains(WebSdk, StringComparison.Ordinal)
                              || File.Exists(Path.Combine(DirectoryOf(project), "Program.cs")))
            .Select(project =>
                $"{project.RelativePath} declares the web SDK or holds a Program.cs. The process of a " +
                "stack is started by its host alone; the API project of a bounded context is a class " +
                "library the host takes in (ADR 0110)")
            .ShouldHold();

    /// <summary>
    /// Every host, references the API library of each bounded context of its stack and nothing else.
    /// </summary>
    /// <remarks>
    /// Both directions. A context left out is a module nobody serves; anything more — an
    /// infrastructure project, a shared layer, a project of the other stack — is the host reaching
    /// beneath the seam a module publishes, which is how a composition root comes to know what a
    /// module is made of.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0110",
        "a host references the API library of each bounded context of its own stack, and nothing else")]
    public void EveryHost_ReferencesTheApiOfEachContextOfItsStack_AndNothingElse() =>
        Hosts
            .Selected("host of a stack")
            .SelectMany(host =>
            {
                var modules = ModulesOf(host).Select(module => module.Name).ToArray();

                return modules.Except(host.ProjectReferences, StringComparer.Ordinal)
                    .Select(module =>
                        $"{host.Name} does not reference {module}. Every bounded context of a stack is " +
                        "served by the host of that stack (ADR 0110)")
                    .Concat(host.ProjectReferences.Except(modules, StringComparer.Ordinal)
                        .Select(reference =>
                            $"{host.Name} references {reference}, which is not the API library of a bounded " +
                            "context of its stack. A host reaches a module through its API library alone (ADR 0110)"));
            })
            .ShouldHold();

    /// <summary>
    /// Every module, is taken in through its one call.
    /// </summary>
    /// <remarks>
    /// The seam has two ends, and each can be missing on its own: an API library that publishes no
    /// <c>Add&lt;Context&gt;Module</c>, and a host that references the library and never calls it —
    /// which compiles, starts, and serves a module whose services were never registered.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0110",
        "the API library of a bounded context publishes one call, Add<Context>Module, and the host of its stack makes it")]
    public void EveryModule_IsTakenInThroughItsOneCall() =>
        Hosts
            .SelectMany(host => ModulesOf(host).Select(module => (Host: host, Module: module)))
            .Selected("bounded context a host serves")
            .SelectMany(entry =>
            {
                var call = $"Add{entry.Module.Context}Module(";
                var published = Directory
                    .EnumerateFiles(DirectoryOf(entry.Module), "*.cs", SearchOption.AllDirectories)
                    .Where(file => !SourceTree.IsGenerated(file))
                    .Any(file => SourceTree.ReadText(file)
                        .Contains($"public static IServiceCollection {call}", StringComparison.Ordinal));
                var made = ProgramOf(entry.Host).Any(line => line.Contains(call, StringComparison.Ordinal));

                return new[]
                {
                    published ? null : $"{entry.Module.Name} publishes no {call}…). A host has no way to take the module in without naming what it is made of (ADR 0110)",
                    made ? null : $"{entry.Host.Name} never calls {call}…). The module is referenced and none of its services are registered (ADR 0110)",
                }.OfType<string>();
            })
            .ShouldHold();

    /// <summary>
    /// No host, registers a service itself.
    /// </summary>
    /// <remarks>
    /// An application service or a dispatcher registered in <c>Program.cs</c> is a host that knows
    /// what a module is made of. The registrations a host makes are calls into the shared API layer
    /// and into the modules — and <c>AddMediator</c>, which a source generator obliges to stay in
    /// the project that starts the process.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0110",
        "a host registers no service of its own: what a module is made of is registered by the module")]
    public void NoHost_RegistersAServiceItself() =>
        Hosts
            .Selected("host of a stack")
            .SelectMany(host => ProgramOf(host)
                .Where(line => Registrations.Any(registration => line.Contains(registration, StringComparison.Ordinal)))
                .Select(line =>
                    $"{host.Name} registers a service in its Program.cs: '{line.Trim()}'. What a module is " +
                    "made of is registered by the module, through its one call (ADR 0110)"))
            .ShouldHold();

    /// <summary>The forms a direct registration takes in a composition root.</summary>
    private static readonly string[] Registrations =
    [
        ".AddTransient<", ".AddScoped<", ".AddSingleton<", ".AddTransient(", ".AddScoped(", ".AddSingleton(",
        ".AddValidatorsFromAssembly(", ".AddCatalogInfrastructure(", ".AddCatalogAuthorization(", ".AddCatalogOpenApi(",
        ".AddSchedulingApplication(", ".AddSchedulingInfrastructure(", ".AddSchedulingOpenApi(",
    ];

    /// <summary>The hosts of the stacks, read from the project graph.</summary>
    private static IReadOnlyList<ProjectFile> Hosts { get; } =
        [.. ProjectGraph.Projects.Where(project => project.IsStackHost)];

    /// <summary>The API library of every bounded context of a host's stack.</summary>
    private static IEnumerable<ProjectFile> ModulesOf(ProjectFile host) =>
        ProjectGraph.Projects.Where(project =>
            project.Context is not null
            && project.BelongsTo(host.Name.Split('.')[1])
            && project.Name.EndsWith(".Api", StringComparison.Ordinal));

    /// <summary>The directory a project file sits in.</summary>
    private static string DirectoryOf(ProjectFile project) =>
        Path.GetDirectoryName(Path.Combine(SourceTree.RepositoryRoot, project.RelativePath))!;

    /// <summary>A project file's own text.</summary>
    private static string SourceOf(ProjectFile project) =>
        SourceTree.ReadText(Path.Combine(SourceTree.RepositoryRoot, project.RelativePath));

    /// <summary>The lines of a host's Program.cs that are code.</summary>
    private static string[] ProgramOf(ProjectFile host) =>
    [
        .. SourceTree.ReadLines(Path.Combine(DirectoryOf(host), "Program.cs"))
            .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))
    ];
}
