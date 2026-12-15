using AwesomeAssertions;
using Mono.Cecil;
using Mono.Cecil.Cil;
using TrainingHub.Architecture.Tests.Framework;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using Xunit;

namespace TrainingHub.Architecture.Tests.Rules;

/// <summary>
/// Whose session it is, decided in one place for every use case of either stack.
/// </summary>
/// <remarks>
/// A session is read by nobody but its trainer, so somebody else's is answered as not found rather
/// than forbidden, and that answer is given by the use case rather than by a policy at the
/// boundary (ADR 0122). What keeps it true is that no use case can reach a session by its
/// identifier except through <see cref="OwnTrainingSessionChange.FindOwnAsync"/>.
/// </remarks>
public sealed class SessionOwnershipRules
{
    /// <summary>
    /// No code loads a session by its identifier past the ownership guard.
    /// </summary>
    /// <remarks>
    /// Read off the compiled method bodies, because the question is a call rather than a
    /// dependency: every use case depends on <see cref="ITrainingSessionRepository"/>, to hand it to
    /// the guard. An async method's body lives in a state machine nested in its type, so a call is
    /// placed by the outermost type that declares it.
    /// </remarks>
    [Fact]
    [ArchitectureRule("0122",
        "every use case that addresses a session by its identifier finds it through one guard, which answers somebody else's as not found")]
    public void NoUseCase_LoadsASessionPastTheOwnershipGuard()
    {
        var guard = typeof(OwnTrainingSessionChange).FullName;
        var lookup = nameof(ITrainingSessionRepository.GetByIdAsync);

        var callers = Solution.Backend
            .SelectMany(assembly => AssemblyDefinition.ReadAssembly(assembly.Location).MainModule.GetTypes())
            .SelectMany(type => type.Methods.Where(method => method.HasBody).Select(method => (Type: type, Method: method)))
            .Where(entry => entry.Method.Body.Instructions.Any(instruction =>
                (instruction.OpCode == OpCodes.Call || instruction.OpCode == OpCodes.Callvirt)
                && instruction.Operand is MethodReference called
                && called.Name == lookup
                && called.DeclaringType.Name == nameof(ITrainingSessionRepository)))
            .Select(entry => (Owner: Outermost(entry.Type).FullName, Name: SourceName(entry.Type, entry.Method)))
            .Distinct()
            .ToList();

        callers.Should().NotBeEmpty("the guard itself loads sessions; a rule that finds no caller at all checks nothing");

        callers
            .Where(caller => caller.Owner != guard)
            .Select(caller =>
                $"{caller.Owner}.{caller.Name} loads a session by its identifier itself. Find it through " +
                $"{nameof(OwnTrainingSessionChange)}.{nameof(OwnTrainingSessionChange.FindOwnAsync)} or one of its " +
                "changes, which answer somebody else's session as not found (ADR 0122)")
            .ShouldHold();
    }

    private static TypeDefinition Outermost(TypeDefinition type)
        => type.DeclaringType is null ? type : Outermost(type.DeclaringType);

    // The method as written rather than as compiled: an async method's body is the MoveNext of a
    // state machine named <Method>d__N, and a lambda's lives in a method named <Method>b__N.
    private static string SourceName(TypeDefinition type, MethodDefinition method)
    {
        var compiled = method.Name.StartsWith("<", StringComparison.Ordinal) ? method.Name : type.Name;
        var end = compiled.IndexOf('>', StringComparison.Ordinal);

        return compiled.StartsWith("<", StringComparison.Ordinal) && end > 1 ? compiled[1..end] : method.Name;
    }
}
