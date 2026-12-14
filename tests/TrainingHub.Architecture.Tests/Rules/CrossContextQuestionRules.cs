using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Application.Queries;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// What one bounded context needs to know of another, it asks through a port no context owns.
/// </summary>
/// <remarks>
/// Scheduling plans a session for a training, and only the Catalog knows whose that training is.
/// One bounded context never references another (ADR 0109), so the question cannot be asked of the
/// Catalog's types: it is declared in <c>TrainingHub.Shared.Application/Queries/</c>, where both
/// contexts reach it, and answered by the infrastructure of the context that knows. ADR 0116
/// records that seam, and this is what keeps a question from getting two answers or none.
/// </remarks>
public sealed class CrossContextQuestionRules
{
    /// <summary>
    /// Every question asked across contexts, is answered by exactly one adapter.
    /// </summary>
    /// <remarks>
    /// Two adapters would make the container's registration order decide which context answers; none
    /// would fail at the first request rather than at the build. Both are the same defect seen from
    /// either side: a seam nobody owns.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0116",
        "a question one context asks another is declared where no context owns it, and answered by exactly one adapter")]
    public void EveryQuestionAskedAcrossContexts_IsAnsweredByExactlyOneAdapter()
    {
        var adapters = Solution.Infrastructures
            .Concat(Solution.CqrsInfrastructures)
            .DeclaredTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .ToArray();

        typeof(ITrainingOwnerAccountQuery).Assembly
            .DeclaredTypes()
            .Where(type => type.IsInterface && type.Namespace == typeof(ITrainingOwnerAccountQuery).Namespace)
            .Selected("question declared in the context-free application layer")
            .Select(port => (port, answers: adapters.Where(port.IsAssignableFrom).ToArray()))
            .Where(pair => pair.answers.Length != 1)
            .Select(pair => pair.answers.Length == 0
                ? $"{pair.port.Name} is answered by no infrastructure. A question nobody answers fails " +
                  "at the first request instead of at the build (ADR 0116)"
                : $"{pair.port.Name} is answered {pair.answers.Length} times " +
                  $"({string.Join(", ", pair.answers.Select(answer => answer.FullName))}). One context " +
                  "knows the fact, and it is the one that answers (ADR 0116)")
            .ShouldHold();
    }

    /// <summary>
    /// The owner of a training, is answered by the Catalog and asked by Scheduling.
    /// </summary>
    /// <remarks>
    /// The first question asked across the two contexts, pinned by name on both ends: an adapter
    /// that moved to Scheduling's infrastructure would be Scheduling reading the Catalog's tables,
    /// which is the reference ADR 0109 refuses, taken through the database instead of through a
    /// project.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0116",
        "the context that knows the fact answers it, in its own infrastructure, and the one that asks holds the port alone")]
    public void TheOwnerOfATraining_IsAnsweredByTheCatalog_AndAskedByScheduling()
    {
        var port = typeof(ITrainingOwnerAccountQuery);

        var answeredElsewhere = Solution.Infrastructures
            .Concat(Solution.CqrsInfrastructures)
            .Where(assembly => assembly != Solution.CatalogInfrastructure)
            .DeclaredTypes()
            .Where(type => type.IsClass && port.IsAssignableFrom(type))
            .Select(type =>
                $"{type.FullName} answers whose a training is outside the Catalog's infrastructure. " +
                "Only the Catalog knows it (ADR 0116)");

        var asked = Solution.LayeredApplications
            .Concat(Solution.CqrsApplications)
            .Where(assembly => assembly.GetName().Name!.Contains(".Scheduling.", StringComparison.Ordinal))
            .Select(assembly => (
                assembly,
                asks: assembly.DeclaredTypes().Any(type => type
                    .GetConstructors()
                    .SelectMany(constructor => constructor.GetParameters())
                    .Any(parameter => parameter.ParameterType == port))))
            .Selected("Scheduling application layer")
            .Where(pair => !pair.asks)
            .Select(pair =>
                $"{pair.assembly.GetName().Name} creates a session without asking whose its training " +
                "is. The trainer of a session is the owner of its training, and only the port says who");

        answeredElsewhere.Concat(asked).ShouldHold();
    }
}
