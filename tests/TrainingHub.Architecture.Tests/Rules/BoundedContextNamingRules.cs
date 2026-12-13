using TrainingHub.Architecture.Tests.Framework;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// Which bounded context a project belongs to, said by its name and by its folder, and the two in
/// agreement.
/// </summary>
/// <remarks>
/// ADR 0108 names every project that belongs to a context
/// <c>TrainingHub.&lt;Stack&gt;.&lt;Context&gt;.&lt;Layer&gt;</c> and files it under
/// <c>src/&lt;Stack&gt;/&lt;Context&gt;/</c>, or <c>tests/&lt;Context&gt;/</c> for its suites. The
/// namespaces follow on their own, because a namespace is the project's name followed by its
/// folders (<see cref="RepositoryConventionRules.EveryNamespace_AgreesWithItsFolder"/>).
/// <para>
/// Two halves that fail separately, because they were broken separately while the convention was
/// being introduced: a project filed under a context folder without naming the context, and a
/// project naming a context while sitting outside its folder.
/// </para>
/// <para>
/// ADR 0109 adds the third case the first record could not name: a layer of the Shared stack that
/// belongs to no context. It carries no context in its name, so it is filed beside the kernel
/// rather than under a context — and a rule of its own holds that, because the two above only
/// know how to place a project that names one.
/// </para>
/// </remarks>
public sealed class BoundedContextNamingRules
{
    /// <summary>The three stacks a context-bound project belongs to.</summary>
    private static readonly IReadOnlyList<string> Stacks = ProjectFile.Stacks;

    /// <summary>
    /// Every project filed under a bounded context, names it.
    /// </summary>
    [Fact]
    [ArchitectureRule("0108",
        "a project that belongs to a bounded context says which in its name: TrainingHub.<Stack>.<Context>.<Layer>")]
    public void EveryProjectInABoundedContext_NamesItsContext() =>
        ProjectGraph.Projects
            .Select(project => (Project: project, Placement: PlacementOf(project.RelativePath)))
            .Where(entry => entry.Placement is not null)
            .Selected("project filed under a bounded context")
            .Where(entry => !NamesItsPlacement(entry.Project.Name, entry.Placement!.Value))
            .Select(entry =>
                $"{entry.Project.RelativePath} is filed under the {entry.Placement!.Value.Context} context and " +
                $"is named {entry.Project.Name}. Its name says {Expected(entry.Placement.Value)}, so " +
                "the assembly and every namespace in it carry the context they belong to (ADR 0108)")
            .ShouldHold();

    /// <summary>
    /// Every project of a stack, lives in the bounded context its name gives.
    /// </summary>
    [Fact]
    [ArchitectureRule("0108",
        "a project that belongs to a bounded context lives under src/<Stack>/<Context>/, or tests/<Context>/ for its suites")]
    public void EveryProjectOfAStack_LivesInTheContextItNames() =>
        ProjectGraph.Projects
            .Where(project => Stacks.Any(stack => project.Name.StartsWith($"TrainingHub.{stack}.", StringComparison.Ordinal)))
            // A shared layer no context owns names none, and has a rule of its own below (ADR 0109).
            .Where(project => !project.IsContextLessSharedLayer)
            // Neither does the host of a stack, which assembles every context of it (ADR 0110).
            .Where(project => !project.IsStackHost)
            .Selected("project named for a stack")
            .Where(project => PlacementOf(project.RelativePath) is not { } placement
                              || !NamesItsPlacement(project.Name, placement))
            .Select(project =>
                $"{project.RelativePath} names a stack and a context, and is not filed under them. " +
                "A project of a stack lives in src/<Stack>/<Context>/<Name>/ — or tests/<Context>/<Name>/ " +
                "for a suite — so the folder a reader opens is the context the name promises (ADR 0108)")
            .ShouldHold();

    /// <summary>
    /// Where a project file sits, read as a stack and a context: <c>src/Stack/Context/Name/Name.csproj</c>
    /// or <c>tests/Context/Name/Name.csproj</c>. Anything else is not filed under a context.
    /// </summary>
    /// <summary>
    /// Every layer no context owns, lives beside the kernel.
    /// </summary>
    /// <remarks>
    /// The outbox, the mail relay, the Identity store and the problem funnel belong to no bounded
    /// context, so the projects holding them name none: <c>TrainingHub.Shared.Application</c>,
    /// <c>.Infrastructure</c> and <c>.Api</c>. Filed under <c>src/Shared/Catalog/</c> they would
    /// say the Catalog owns them, which is the statement the split exists to withdraw.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0109",
        "a layer of the Shared stack that belongs to no bounded context is named TrainingHub.Shared.<Layer> and lives beside the kernel, under src/Shared/")]
    public void EveryLayerNoContextOwns_LivesBesideTheKernel() =>
        ProjectGraph.Projects
            .Where(project => project.IsContextLessSharedLayer)
            .Selected("project of a shared layer that names no context")
            .Where(project => project.RelativePath != ExpectedPathOf(project))
            .Select(project =>
                $"{project.RelativePath} names no bounded context and is not filed beside the kernel. " +
                $"It belongs at {ExpectedPathOf(project)}: a shared layer no context owns lives under " +
                "src/Shared/ in a folder of its own name, and its suite under tests/ (ADR 0109)")
            .ShouldHold();

    /// <summary>
    /// Every host of a stack, lives at the root of its stack.
    /// </summary>
    /// <remarks>
    /// A host starts the process and assembles the bounded contexts of its stack, so it belongs to
    /// none of them: <c>TrainingHub.DDD.Host</c>, <c>TrainingHub.DDDWithCqrs.Host</c>. It sits
    /// beside the context folders, in a folder carrying its own name and with no folder in
    /// between — <c>src/DDD/Host/</c> would read as a third bounded context, the same false
    /// statement ADR 0109 refused for <c>src/Shared/Platform/</c>.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0110",
        "the host of a stack is named TrainingHub.<Stack>.Host and lives at the root of its stack, under src/<Stack>/, beside the bounded contexts it assembles")]
    public void EveryHostOfAStack_LivesAtTheRootOfItsStack() =>
        ProjectGraph.Projects
            .Where(project => project.IsStackHost)
            .Selected("host of a stack")
            .Where(project => project.RelativePath != ExpectedPathOfHost(project))
            .Select(project =>
                $"{project.RelativePath} is the host of a stack and is not filed at the root of it. " +
                $"It belongs at {ExpectedPathOfHost(project)}: a host assembles the bounded contexts of " +
                "its stack and belongs to none, so it lives beside their folders (ADR 0110)")
            .ShouldHold();

    /// <summary>Where the host of a stack is filed: at the root of the stack, in a folder of its own name.</summary>
    private static string ExpectedPathOfHost(ProjectFile project) =>
        $"src/{project.Name.Split('.')[1]}/{project.Name}/{project.Name}.csproj";

    /// <summary>Where a project that names no context is filed: beside the kernel, or under tests/.</summary>
    private static string ExpectedPathOf(ProjectFile project) =>
        project.Name.Split('.').Length == 3
            ? $"src/Shared/{project.Name}/{project.Name}.csproj"
            : $"tests/{project.Name}/{project.Name}.csproj";

    private static (string? Stack, string Context, string Folder)? PlacementOf(string relativePath)
    {
        var segments = relativePath.Split('/');

        return segments switch
        {
            ["src", var stack, var context, var folder, _] when Stacks.Contains(stack, StringComparer.Ordinal) =>
                (stack, context, folder),
            ["tests", var context, var folder, _] when !context.StartsWith("TrainingHub.", StringComparison.Ordinal) =>
                (null, context, folder),
            _ => null,
        };
    }

    /// <summary>
    /// Whether a name carries the stack and context its folder gives, and the folder is the name.
    /// A suite may test any of the stacks, so under <c>tests/</c> only the context is fixed.
    /// </summary>
    private static bool NamesItsPlacement(string name, (string? Stack, string Context, string Folder) placement) =>
        placement.Folder == name
        && (placement.Stack is { } stack
            ? name.StartsWith($"TrainingHub.{stack}.{placement.Context}.", StringComparison.Ordinal)
            : Stacks.Any(any => name.StartsWith($"TrainingHub.{any}.{placement.Context}.", StringComparison.Ordinal)));

    /// <summary>The name a placement calls for, the way a failure message states it.</summary>
    private static string Expected((string? Stack, string Context, string Folder) placement) =>
        placement.Stack is { } stack
            ? $"TrainingHub.{stack}.{placement.Context}.<Layer>, in a folder of the same name"
            : $"TrainingHub.<Stack>.{placement.Context}.<Layer>.<Suite>, in a folder of the same name";
}
