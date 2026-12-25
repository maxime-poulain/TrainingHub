using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace TrainingHub.Architecture.Tests.Framework;

/// <summary>
/// Who calls a method, read off the compiled bodies, for the rules whose question is a call rather
/// than a dependency.
/// </summary>
/// <remarks>
/// A type can depend on a port to hand it on and never call it; only the instructions say who asks.
/// An async method's body lives in a state machine nested in its type, and a lambda's in a method of
/// a nested closure, so each caller is placed by the outermost type that declares it and named as it
/// was written. A method handed over as a delegate counts as a call of whoever hands it over, since it is
/// only handed over to be called. A method an expression tree names counts only when the rule asks for it: a query
/// reads a property that way, and an entity configuration describes a conversion it runs later.
/// </remarks>
internal static class CompiledCalls
{
    /// <summary>
    /// Every method that calls the named method of the named type, in the given assemblies.
    /// </summary>
    /// <param name="assemblies">Where to read the bodies.</param>
    /// <param name="declaringTypeName">The short name of the type that declares the called method.</param>
    /// <param name="methodName">The name of the called method.</param>
    /// <param name="inQueries">Whether a method named by an expression tree counts too, as in a LINQ query.</param>
    /// <returns>Each caller once, as its outermost type's full name and the method as written.</returns>
    public static IReadOnlyList<(string Owner, string Name)> To(
        IEnumerable<Assembly> assemblies, string declaringTypeName, string methodName, bool inQueries = false)
        => [.. assemblies
            .SelectMany(assembly => AssemblyDefinition.ReadAssembly(assembly.Location).MainModule.GetTypes())
            .SelectMany(type => type.Methods.Where(method => method.HasBody).Select(method => (Type: type, Method: method)))
            .Where(entry => entry.Method.Body.Instructions.Any(instruction =>
                (instruction.OpCode == OpCodes.Call || instruction.OpCode == OpCodes.Callvirt
                    || instruction.OpCode == OpCodes.Ldftn || instruction.OpCode == OpCodes.Ldvirtftn
                    || (inQueries && instruction.OpCode == OpCodes.Ldtoken))
                && instruction.Operand is MethodReference called
                && called.Name == methodName
                && called.DeclaringType.Name == declaringTypeName))
            .Select(entry => (Owner: Outermost(entry.Type).FullName, Name: SourceName(entry.Type, entry.Method)))
            .Distinct()];

    private static TypeDefinition Outermost(TypeDefinition type)
        => type.DeclaringType is null ? type : Outermost(type.DeclaringType);

    // The method as written rather than as compiled: an async method's body is the MoveNext of a
    // state machine named <Method>d__N, and a lambda's lives in a method named <Method>b__N. An
    // async lambda nests the two, <<Method>b__N>d, so the name starts after every opening bracket.
    private static string SourceName(TypeDefinition type, MethodDefinition method)
    {
        var compiled = method.Name.StartsWith("<", StringComparison.Ordinal) ? method.Name : type.Name;
        var start = compiled.Length - compiled.TrimStart('<').Length;
        var end = compiled.IndexOf('>', StringComparison.Ordinal);

        return start > 0 && end > start ? compiled[start..end] : method.Name;
    }
}
