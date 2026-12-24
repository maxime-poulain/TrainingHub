using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TrainingHub.Shared.Common.Errors;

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
    private static readonly Lazy<(IReadOnlyList<DeclaredLocal> Locals, IReadOnlyList<AuthoredSentence> Sentences)> BoundOnce = new(Bind);

    /// <summary>
    /// Every local variable a hand-written source file declares, however it is declared, with the
    /// type the compiler gives it.
    /// </summary>
    /// <remarks>
    /// A variable declaration, a <c>foreach</c> variable, a pattern's or an <c>out</c> variable's
    /// designation and a <c>catch</c> variable. A parameter, a lambda's included, is not a local.
    /// </remarks>
    public static IReadOnlyList<DeclaredLocal> Locals => BoundOnce.Value.Locals;

    /// <summary>
    /// Every string a hand-written file under <c>src/</c> turns into the sentence of a refusal.
    /// </summary>
    /// <remarks>
    /// Found by the conversion to <see cref="ErrorSentence"/> the compiler inserts, wherever the
    /// string is written: beside its code, in a helper that answers a sentence, or as an argument a
    /// method passes on. The text alone cannot tell such a string from any other.
    /// </remarks>
    public static IReadOnlyList<AuthoredSentence> Sentences => BoundOnce.Value.Sentences;

    private static (IReadOnlyList<DeclaredLocal> Locals, IReadOnlyList<AuthoredSentence> Sentences) Bind()
    {
        var parseOptions = new CSharpParseOptions(LanguageVersion.Preview);
        var compilationOptions = new CSharpCompilationOptions(
            OutputKind.DynamicallyLinkedLibrary,
            nullableContextOptions: NullableContextOptions.Enable);
        var references = LoadedAssemblies();
        var projectDirectories = SourceTree.ProjectFiles.Select(Path.GetDirectoryName).ToHashSet(StringComparer.Ordinal);
        var locals = new ConcurrentBag<DeclaredLocal>();
        var sentences = new ConcurrentBag<AuthoredSentence>();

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

                if (SourceTree.Relative(tree.FilePath).StartsWith("src/", StringComparison.Ordinal))
                {
                    foreach (var expression in tree.GetRoot().DescendantNodes().OfType<ExpressionSyntax>()
                        .Where(expression => BecomesASentence(expression, model)))
                    {
                        sentences.Add(new AuthoredSentence(
                            tree.FilePath,
                            expression.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                            CodeBefore(expression),
                            TemplatesOf(expression, model)));
                    }
                }
            }
        });

        return (
            [.. locals.OrderBy(local => local.Path, StringComparer.Ordinal).ThenBy(local => local.Line)],
            [.. sentences.OrderBy(sentence => sentence.Path, StringComparer.Ordinal).ThenBy(sentence => sentence.Line)]);
    }

    /// <summary>Whether the compiler converts a string expression into the sentence of a refusal.</summary>
    /// <remarks>
    /// The syntax is asked first, because it is cheap and a conversion only happens where a value is
    /// handed over: an argument, an answer, an assignment or one branch of a choice.
    /// </remarks>
    private static bool BecomesASentence(ExpressionSyntax expression, SemanticModel model) =>
        expression.Parent is ArgumentSyntax
            or ArrowExpressionClauseSyntax
            or ReturnStatementSyntax
            or LambdaExpressionSyntax
            or EqualsValueClauseSyntax
            or AssignmentExpressionSyntax
            or ConditionalExpressionSyntax
            or SwitchExpressionArmSyntax
        && model.GetTypeInfo(expression) is
        {
            Type.SpecialType: SpecialType.System_String,
            ConvertedType.Name: nameof(ErrorSentence)
        };

    /// <summary>The argument written before the sentence, where a refusal names its code.</summary>
    private static ExpressionSyntax? CodeBefore(ExpressionSyntax expression) =>
        expression.Parent is ArgumentSyntax { Parent: ArgumentListSyntax list } argument
        && list.Arguments.IndexOf(argument) is > 0 and var index
            ? list.Arguments[index - 1].Expression
            : null;

    /// <summary>
    /// The templates a string expression can hand over, with <see langword="null"/> for one that
    /// reaches the sentence as a finished text.
    /// </summary>
    /// <remarks>
    /// An interpolated string keeps its values only where the compiler converts it directly. Inside
    /// a condition, or joined to a plain literal, it is a finished text before the conversion.
    /// </remarks>
    private static IReadOnlyList<string?> TemplatesOf(ExpressionSyntax expression, SemanticModel model)
    {
        if (expression is ConditionalExpressionSyntax either)
        {
            return
            [
                .. new[] { either.WhenTrue, either.WhenFalse }
                    .SelectMany(branch => branch is InterpolatedStringExpressionSyntax ? [null] : TemplatesOf(branch, model))
            ];
        }

        if (expression is InterpolatedStringExpressionSyntax interpolated)
        {
            var values = 0;

            return
            [
                string.Concat(interpolated.Contents.Select(content => content is InterpolationSyntax value
                    ? $"{{{values++}{value.FormatClause?.ToString().Replace("\\\\", "\\", StringComparison.Ordinal)}}}"
                    : ((InterpolatedStringTextSyntax)content).TextToken.ValueText
                        .Replace("{", "{{", StringComparison.Ordinal)
                        .Replace("}", "}}", StringComparison.Ordinal)))
            ];
        }

        return model.GetConstantValue(expression) is { HasValue: true, Value: string sentence }
            ? [sentence.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal)]
            : [null];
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

/// <summary>
/// One string the sources turn into the sentence of a refusal.
/// </summary>
/// <param name="Path">The absolute path of the source file.</param>
/// <param name="Line">The line the string starts on, from one.</param>
/// <param name="Code">The argument written before it, or <see langword="null"/> when it stands alone.</param>
/// <param name="Templates">
/// What it says, one template per branch, with <see langword="null"/> for a text the sources do not write.
/// </param>
internal sealed record AuthoredSentence(string Path, int Line, ExpressionSyntax? Code, IReadOnlyList<string?> Templates);
