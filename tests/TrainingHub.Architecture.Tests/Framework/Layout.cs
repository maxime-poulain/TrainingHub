using System.Reflection;

namespace TrainingHub.Architecture.Tests.Framework;

/// <summary>
/// Where the layers live on disk, derived from the assemblies the rules already name.
/// </summary>
/// <remarks>
/// A rule that reads files has to say where to look, and for a long time each said it with a
/// literal: the domain's folder in three files, the two hosts' <c>Program.cs</c> in six, the path
/// of one adapter in a dozen. A literal is a second statement of something <see cref="Solution"/>
/// and <see cref="ProjectGraph"/> already know, and it fails in the worst way: a prefix that no
/// longer matches anything makes its rule select less and go on passing.
/// <para>
/// So a folder is computed here from the assembly that is compiled in it. The assembly comes from a
/// type, which makes a rename a compile error; its project is found by name, which throws when it
/// is gone; and a layer that gains a project gains a folder without anybody editing a rule
/// (ADR 0108).
/// </para>
/// </remarks>
internal static class Layout
{
    /// <summary>The folders that hold a domain model.</summary>
    public static IReadOnlyList<string> DomainSources { get; } = [.. Solution.Domains.Select(SourceRoot)];

    /// <summary>The folders of the application layers both hosts share.</summary>
    public static IReadOnlyList<string> ApplicationSources { get; } = [.. Solution.Applications.Select(SourceRoot)];

    /// <summary>The folders of the infrastructure both hosts share.</summary>
    public static IReadOnlyList<string> InfrastructureSources { get; } = [.. Solution.Infrastructures.Select(SourceRoot)];

    /// <summary>The folders of the class libraries that declare the shared HTTP boundary.</summary>
    public static IReadOnlyList<string> ApiLibrarySources { get; } = [.. Solution.ApiLibraries.Select(SourceRoot)];

    /// <summary>The folders of the two stacks' own code: what makes each application style a style.</summary>
    public static IReadOnlyList<string> StackSources { get; } = [.. Solution.Stacks.Select(SourceRoot)];

    /// <summary>The folders of the kernel and of the three generic layers, which name no bounded context.</summary>
    public static IReadOnlyList<string> GenericSources { get; } =
        [SourceRoot(Solution.Kernel), .. Solution.GenericLayers.Select(SourceRoot)];

    /// <summary>
    /// The projects of the inner circle: the kernel, every bounded context's domain, every
    /// application layer, and the two stacks' routing domain projects.
    /// </summary>
    /// <remarks>
    /// A list of projects rather than a suffix. Two rules used to select the circle by a name
    /// ending in <c>.Domain</c> or <c>.Application</c>, and a context's domain is called
    /// <c>TrainingHub.Shared.Domain.TrainingCatalog</c>: it ends in neither, so it would have left
    /// both rules without either of them failing (ADR 0108). The two routing projects hold no
    /// type to anchor on, so they are named — and a name that matches no project throws.
    /// </remarks>
    public static IReadOnlyList<ProjectFile> InnerCircleProjects { get; } =
    [
        .. new[] { Solution.Kernel }
            .Concat(Solution.Domains)
            .Concat(Solution.Applications)
            .Concat([Solution.LayeredApplication, Solution.CqrsApplication])
            .Select(assembly => ProjectGraph.Project(assembly.GetName().Name!)),
        ProjectGraph.Project("TrainingHub.DDD.Domain"),
        ProjectGraph.Project("TrainingHub.DDDWithCqrs.Domain")
    ];

    /// <summary>The folders of the two API hosts.</summary>
    public static IReadOnlyList<string> ApiHostSources { get; } = [.. Solution.Hosts.Select(SourceRoot)];

    /// <summary>The entry point of each API host, as a path of this platform relative to the root.</summary>
    public static IReadOnlyList<string> ApiHostPrograms { get; } =
    [
        .. ApiHostSources.Select(root => Path.Combine([.. root.TrimEnd('/').Split('/'), "Program.cs"]))
    ];

    /// <summary>
    /// The folder of the project an assembly is compiled from: relative to the repository root,
    /// forward slashes, and a trailing one so that it can be used as a prefix.
    /// </summary>
    /// <param name="assembly">An assembly of this solution.</param>
    /// <returns>The folder, for example <c>src/DDD/Api/</c>.</returns>
    public static string SourceRoot(Assembly assembly)
    {
        var project = ProjectGraph.Project(assembly.GetName().Name!);

        return project.RelativePath[..(project.RelativePath.LastIndexOf('/', StringComparison.Ordinal) + 1)];
    }

    /// <summary>
    /// The source file a type is declared in: relative to the repository root, forward slashes.
    /// </summary>
    /// <remarks>
    /// Derived from two conventions other rules already hold — a namespace is its project's name
    /// followed by its folders, and a file is named for the type it declares — so a rule that is
    /// about one adapter names the adapter, which the compiler checks, instead of a path nothing
    /// checks. A type that moves keeps being found; one whose file is not where its name says
    /// throws, and a throw is not silence.
    /// </remarks>
    /// <param name="type">A type declared in this solution.</param>
    /// <returns>The file, for example <c>src/DDD/Api/Controller/TrainerController.cs</c>.</returns>
    public static string FileOf(Type type)
    {
        var project = type.Assembly.GetName().Name!;
        var folders = type.Namespace is { } declared && declared.Length > project.Length
            ? declared[(project.Length + 1)..].Replace('.', '/') + "/"
            : string.Empty;

        var file = $"{SourceRoot(type.Assembly)}{folders}{type.Name.Split('`')[0]}.cs";

        return File.Exists(Path.Combine(SourceTree.RepositoryRoot, file.Replace('/', Path.DirectorySeparatorChar)))
            ? file
            : throw new InvalidOperationException(
                $"{type.FullName} is expected in '{file}', by the convention that a namespace is its " +
                "project followed by its folders and a file is named for its type, and no such file " +
                "exists. A rule reads that file; until it is found, the rule has no subject.");
    }

    /// <summary>The absolute path of the source file a type is declared in.</summary>
    /// <param name="type">A type declared in this solution.</param>
    /// <returns>The path, for a rule that opens the file rather than names it.</returns>
    public static string PathOf(Type type) =>
        Path.Combine(SourceTree.RepositoryRoot, FileOf(type).Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Whether a repository-relative file belongs to a domain model.</summary>
    /// <param name="relativeFile">The file, relative to the repository root.</param>
    /// <returns><see langword="true"/> when it sits under one of <see cref="DomainSources"/>.</returns>
    public static bool IsDomainSource(string relativeFile) =>
        DomainSources.Any(root => relativeFile.StartsWith(root, StringComparison.Ordinal));
}
