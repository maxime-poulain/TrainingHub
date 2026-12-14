using System.Reflection;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// The identifier of an account is the kernel's, because an account belongs to no bounded context.
/// </summary>
/// <remarks>
/// <c>UserId</c> was declared in the Catalog's domain while the Catalog was the only context.
/// Scheduling names the account behind an enrollment, and one bounded context never references
/// another (ADR 0109): left where it was, the type would have been either unreachable or declared
/// twice. ADR 0112 moves it to the kernel, and this is what keeps a second one from appearing.
/// </remarks>
public sealed class AccountIdentifierRules
{
    /// <summary>
    /// The account identifier, is declared in the kernel and nowhere else.
    /// </summary>
    [Fact]
    [ArchitectureRule("0112",
        "the identifier of an account is declared once, in the kernel, and no bounded context declares another")]
    public void TheAccountIdentifier_IsDeclaredInTheKernel_AndNowhereElse()
    {
        string[] names = ["UserId", "AccountId", "MemberId"];

        var misplaced = typeof(UserId).Assembly == Solution.Kernel
            ? Array.Empty<string>()
            :
            [
                $"UserId is declared in {typeof(UserId).Assembly.GetName().Name}. An account belongs to " +
                "no bounded context, so its identifier is the kernel's (ADR 0112)"
            ];

        Solution.Backend
            .Where(assembly => assembly != Solution.Kernel)
            .DeclaredTypes()
            .Selected("type declared outside the kernel")
            .Where(type => names.Contains(type.Name, StringComparer.Ordinal))
            .Select(type =>
                $"{type.FullName} is a second identifier of an account. Every context names an account " +
                "with the kernel's UserId (ADR 0112)")
            .Concat(misplaced)
            .ShouldHold();
    }

    /// <summary>
    /// No Scheduling type, names a trainer by an account.
    /// </summary>
    /// <remarks>
    /// A trainer is a role the Catalog models, and Scheduling names one by the Catalog's trainer,
    /// with a <c>TrainerId</c> of its own; the kernel's <c>UserId</c> is kept for an account that
    /// acts, such as the one recording a reschedule (ADR 0120). Read off every member and parameter
    /// whose name speaks of a trainer, in every Scheduling assembly, so a session, a calendar, a
    /// repository question or a use case that slipped back to the account fails here rather than
    /// in a consumer that cannot find the sessions a fact names.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0120",
        "a session names its trainer by the catalog's trainer, never by the account behind them")]
    public void NoSchedulingType_NamesATrainerByAnAccount()
    {
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                                      | BindingFlags.Static | BindingFlags.DeclaredOnly;

        static bool IsAnAccount(Type type) => (Nullable.GetUnderlyingType(type) ?? type) == typeof(UserId);
        static bool SpeaksOfATrainer(string? name) =>
            name is not null && name.Contains("trainer", StringComparison.OrdinalIgnoreCase);

        var scheduling = new[] { Solution.SchedulingDomain, Solution.SchedulingApplication, Solution.SchedulingInfrastructure }
            .Concat(Solution.LayeredApplications)
            .Concat(Solution.CqrsApplications)
            .Concat(Solution.CqrsInfrastructures)
            .Where(assembly => assembly.GetName().Name!.Contains(".Scheduling.", StringComparison.Ordinal))
            .Distinct()
            .ToArray();

        var types = scheduling.DeclaredTypes().Selected("type declared by Scheduling").ToArray();

        var members = types.SelectMany(type => type.GetProperties(Declared)
                .Where(property => SpeaksOfATrainer(property.Name) && IsAnAccount(property.PropertyType))
                .Select(property => $"{type.FullName}.{property.Name}")
            .Concat(type.GetFields(Declared)
                .Where(field => SpeaksOfATrainer(field.Name) && IsAnAccount(field.FieldType))
                .Select(field => $"{type.FullName}.{field.Name}"))
            .Concat(type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared))
                .SelectMany(method => method.GetParameters()
                    .Where(parameter => SpeaksOfATrainer(parameter.Name) && IsAnAccount(parameter.ParameterType))
                    .Select(parameter => $"{type.FullName}.{method.Name}({parameter.Name})"))));

        var keyedByAnAccount = types
            .Where(type => SpeaksOfATrainer(type.Name)
                           && type.BaseType is { IsGenericType: true } baseType
                           && baseType.GetGenericArguments().Any(IsAnAccount))
            .Select(type => type.FullName!);

        members
            .Concat(keyedByAnAccount)
            .Select(name =>
                $"{name} names a trainer by an account. Scheduling names a trainer by the Catalog's " +
                "trainer, with a TrainerId of its own; UserId is for an account that acts (ADR 0120)")
            .ShouldHold();
    }
}
