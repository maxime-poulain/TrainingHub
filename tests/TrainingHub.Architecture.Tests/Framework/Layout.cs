using System.Reflection;

namespace TrainingHub.Architecture.Tests.Framework;

/// <summary>
/// Where the layers live on disk, derived from the assemblies the rules already name.
/// </summary>
/// <remarks>
/// A rule that reads files has to say where to look, and for a long time each said it with a
/// literal: <c>"src/TrainingHub.Shared.Domain/"</c> in three files, the two hosts' <c>Program.cs</c>
/// in six. A literal is a second statement of something <see cref="Solution"/> and
/// <see cref="ProjectGraph"/> already know, and it fails in the worst way: a prefix that no longer
/// matches anything makes its rule select less and go on passing.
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

    /// <summary>Whether a repository-relative file belongs to a domain model.</summary>
    /// <param name="relativeFile">The file, relative to the repository root.</param>
    /// <returns><see langword="true"/> when it sits under one of <see cref="DomainSources"/>.</returns>
    public static bool IsDomainSource(string relativeFile) =>
        DomainSources.Any(root => relativeFile.StartsWith(root, StringComparison.Ordinal));
}
