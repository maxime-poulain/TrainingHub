using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TrainingHub.Architecture.Tests.Framework;

/// <summary>
/// The solution's sources as the compiler binds them, for the rules that need a type the text does
/// not write.
/// </summary>
/// <remarks>
/// A <c>var</c> says nothing of what it holds, and an optimized assembly keeps no slot for most of
/// its locals, so neither the text nor the compiled metadata can answer what type a local variable
/// has. The compiler can: each project under <c>src/</c> and <c>tests/</c> is parsed and bound
/// again here, once per test run (ADR 0131).
/// <para>
/// One compilation per project, against the assemblies this test process already loads: its trusted
/// platform assemblies are the framework and every assembly of every project the suite references,
/// which is the whole solution and every package it depends on. The project's own assembly is left
/// out, because its sources stand in for it. The implicit global usings the SDK writes into
/// <c>obj/</c> at build are added; without them nothing in a project would bind. So the sources are
/// read after a build of the same configuration as this suite, which is how the suite always runs.
/// </para>
/// <para>
/// A generated file is bound with its project, since the rest of the project names its types, and
/// left out of what is reported: it is outside every convention about how code is written.
/// </para>
/// </remarks>
internal static class BoundSources
{
    private static readonly Lazy<IReadOnlyList<DeclaredLocal>> LocalsOnce = new(BindLocals);

    /// <summary>
    /// Every local variable a hand-written source file declares, however it is declared, with the
    /// type the compiler gives it.
    /// </summary>
    /// <remarks>
    /// A variable declaration, a <c>foreach</c> variable, a pattern's or an <c>out</c> variable's
    /// designation and a <c>catch</c> variable. A parameter, a lambda's included, is not a local.
    /// </remarks>
    public static IReadOnlyList<DeclaredLocal> Locals => LocalsOnce.Value;

    private static IReadOnlyList<DeclaredLocal> BindLocals()
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
        var compilationOptions = new CSharpCompilationOptions(
            OutputKind.DynamicallyLinkedLibrary,
            nullableContextOptions: NullableContextOptions.Enable);
        var references = LoadedAssemblies();
        var projectDirectories = SourceTree.ProjectFiles.Select(Path.GetDirectoryName).ToHashSet(StringComparer.Ordinal);
        var locals = new ConcurrentBag<DeclaredLocal>();

        Parallel.ForEach(SourceTree.ProjectFiles, project =>
        {
            var name = Path.GetFileNameWithoutExtension(project);
            var directory = Path.GetDirectoryName(project)!;
            var trees = SourcesOf(directory, projectDirectories)
                .Append(GlobalUsingsOf(directory, name))
                .Where(File.Exists)
                .Select(path => CSharpSyntaxTree.ParseText(SourceTree.ReadText(path), parseOptions, path))
                .ToArray();

            var compilation = CSharpCompilation.Create(
                name,
                trees,
                references.Where(reference => !string.Equals(reference.Name, name, StringComparison.OrdinalIgnoreCase))
                    .Select(reference => reference.Reference),
                compilationOptions);

            foreach (var tree in trees.Where(tree => IsHandWritten(tree.FilePath, directory)))
            {
                var model = compilation.GetSemanticModel(tree);

                foreach (var node in tree.GetRoot().DescendantNodes().Where(DeclaresALocal))
                {
                    if (model.GetDeclaredSymbol(node) is ILocalSymbol local)
                    {
                        locals.Add(new DeclaredLocal(
                            tree.FilePath,
                            node.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                            local.Name,
                            local.Type));
                    }
                }
            }
        });

        return [.. locals.OrderBy(local => local.Path, StringComparer.Ordinal).ThenBy(local => local.Line)];
    }

    /// <summary>The syntax that can declare a local variable.</summary>
    private static bool DeclaresALocal(SyntaxNode node) =>
        node is VariableDeclaratorSyntax
            or SingleVariableDesignationSyntax
            or ForEachStatementSyntax
            or CatchDeclarationSyntax;

    /// <summary>
    /// A project's own source files: under its directory, outside build output, and not inside the
    /// directory of another project nested below it.
    /// </summary>
    private static IEnumerable<string> SourcesOf(string directory, IReadOnlySet<string?> projectDirectories) =>
        SourceTree.SourceFiles
            .Where(path => path.StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Where(path => OwningProjectDirectory(path, projectDirectories) == directory);

    private static string? OwningProjectDirectory(string path, IReadOnlySet<string?> projectDirectories)
    {
        var directory = Path.GetDirectoryName(path);

        while (directory is not null && !projectDirectories.Contains(directory))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return directory;
    }

    /// <summary>
    /// The global usings the SDK generated for a project at build, in the configuration and for the
    /// framework this suite was built with.
    /// </summary>
    private static string GlobalUsingsOf(string directory, string name)
    {
        var output = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));

        return Path.Combine(directory, "obj", output.Parent!.Name, output.Name, $"{name}.GlobalUsings.g.cs");
    }

    private static bool IsHandWritten(string path, string directory) =>
        !path.StartsWith(Path.Combine(directory, "obj") + Path.DirectorySeparatorChar, StringComparison.Ordinal)
        && !SourceTree.IsGenerated(path);

    /// <summary>Every assembly this test process loads, by simple name, each read once.</summary>
    private static IReadOnlyList<(string Name, MetadataReference Reference)> LoadedAssemblies() =>
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(path => path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            .DistinctBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .Select(path => (Path.GetFileNameWithoutExtension(path), (MetadataReference)MetadataReference.CreateFromFile(path)))
    ];
}

/// <summary>
/// One local variable, where it is declared and what the compiler says it holds.
/// </summary>
/// <param name="Path">The absolute path of the source file.</param>
/// <param name="Line">The line the variable is declared on, from one.</param>
/// <param name="Name">The variable's name.</param>
/// <param name="Type">The type the compiler gives it.</param>
internal sealed record DeclaredLocal(string Path, int Line, string Name, ITypeSymbol Type);
