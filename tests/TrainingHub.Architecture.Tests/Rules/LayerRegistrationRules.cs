using System.Text.RegularExpressions;
using TrainingHub.Architecture.Tests.Framework;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// Each layer registers what it declares, and the module's one call only calls the layers.
/// </summary>
/// <remarks>
/// ADR 0110 gave every bounded context one call a host makes, and wrote the registrations of the
/// application layer inside it: the API library named the application services of one stack and
/// the validators and dispatchers of the other. ADR 0111 moves each registration to the project
/// that declares what is registered, and leaves the module's call as the list of its layers.
/// <para>
/// Read from the source files, because a registration is a statement inside a method and
/// reflection sees the method, not what it calls.
/// </para>
/// </remarks>
public sealed partial class LayerRegistrationRules
{
    /// <summary>The forms a direct registration of a service takes.</summary>
    private static readonly string[] DirectRegistrations =
    [
        ".AddTransient<", ".AddScoped<", ".AddSingleton<", ".AddTransient(", ".AddScoped(", ".AddSingleton(",
        ".AddValidatorsFromAssembly(",
    ];

    /// <summary>
    /// No module, registers a service of another layer.
    /// </summary>
    [Fact]
    [ArchitectureRule("0111",
        "the module's one call registers no application service, validator, dispatcher or repository itself: it calls the registration of each layer")]
    public void NoModule_RegistersAServiceOfAnotherLayer() =>
        ModuleFiles
            .Selected("file publishing a module's one call")
            .SelectMany(file => SourceTree.ReadLines(file)
                .Where(line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal))
                .Where(line => DirectRegistrations.Any(form => line.Contains(form, StringComparison.Ordinal)))
                .Select(line =>
                    $"{SourceTree.Relative(file)} registers a service itself: '{line.Trim()}'. A service is " +
                    "registered by the project that declares it, and the module calls that project's method (ADR 0111)"))
            .ShouldHold();

    /// <summary>
    /// Every registration a layer publishes, is called by its module.
    /// </summary>
    /// <remarks>
    /// The other end of the same seam. A layer that publishes <c>Add&lt;Context&gt;Application</c>
    /// and a module that never calls it is a stack whose services are declared, registered nowhere,
    /// and missed on the first request rather than at start-up.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0111",
        "every registration a layer of a stack publishes is called by the module of that stack, and by nothing else")]
    public void EveryRegistrationALayerPublishes_IsCalledByItsModule() =>
        ProjectGraph.Projects
            .Where(project => project.Context is not null
                              && ProjectFile.HostedStacks.Any(project.BelongsTo)
                              && !project.Name.EndsWith(".Api", StringComparison.Ordinal))
            .SelectMany(layer => PublishedRegistrations(layer).Select(method => (Layer: layer, Method: method)))
            .Selected("registration a layer of a stack publishes")
            .Where(entry => !ModuleOf(entry.Layer)
                .Any(file => SourceTree.ReadText(file).Contains($".{entry.Method}(", StringComparison.Ordinal)))
            .Select(entry =>
                $"{entry.Layer.Name} publishes {entry.Method}(…) and the module of its stack never calls it. " +
                "What the layer declares is registered nowhere (ADR 0111)")
            .ShouldHold();

    /// <summary>The files that publish the one call of a module, in every hosted stack.</summary>
    private static IEnumerable<string> ModuleFiles =>
        ProjectGraph.Projects
            .Where(project => project.Context is not null
                              && ProjectFile.HostedStacks.Any(project.BelongsTo)
                              && project.Name.EndsWith(".Api", StringComparison.Ordinal))
            .SelectMany(ModuleFilesOf);

    /// <summary>The files of an API library that publish its module's call.</summary>
    private static IEnumerable<string> ModuleFilesOf(ProjectFile api) =>
        SourceFilesOf(api).Where(file => SourceTree.ReadText(file)
            .Contains($"public static IServiceCollection Add{api.Context}Module(", StringComparison.Ordinal));

    /// <summary>The module files of the stack and the context a layer belongs to.</summary>
    private static IEnumerable<string> ModuleOf(ProjectFile layer) =>
        ProjectGraph.Projects
            .Where(project => project.Context == layer.Context
                              && project.BelongsTo(layer.Name.Split('.')[1])
                              && project.Name.EndsWith(".Api", StringComparison.Ordinal))
            .SelectMany(ModuleFilesOf);

    /// <summary>The names of the registration methods a project publishes.</summary>
    private static IEnumerable<string> PublishedRegistrations(ProjectFile project) =>
        SourceFilesOf(project)
            .SelectMany(file => PublishedRegistration().Matches(SourceTree.ReadText(file)))
            .Select(match => match.Groups["method"].Value);

    /// <summary>The source files a project holds.</summary>
    private static IEnumerable<string> SourceFilesOf(ProjectFile project) =>
        Directory
            .EnumerateFiles(
                Path.GetDirectoryName(Path.Combine(SourceTree.RepositoryRoot, project.RelativePath))!,
                "*.cs",
                SearchOption.AllDirectories)
            .Where(file => !SourceTree.IsGenerated(file));

    [GeneratedRegex(@"public static IServiceCollection (?<method>Add\w+)\(\s*this IServiceCollection")]
    private static partial Regex PublishedRegistration();
}
