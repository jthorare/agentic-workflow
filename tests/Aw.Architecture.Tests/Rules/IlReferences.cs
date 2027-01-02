using System.Collections.Concurrent;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace Aw.Architecture.Tests.Rules;

/// <summary>
/// The namespace references inside an assembly's method bodies, read from its IL. ArchUnitNET's model misses calls made in an async lambda, and in Release builds those in an async method too:
/// the compiler moves both into nested types. Here every nested type's code counts for the outermost type that holds it. A const is copied into its caller by the compiler, so no rule sees that one.
/// </summary>
internal static class IlReferences
{
    private static readonly ConcurrentDictionary<string, ILookup<string, string>> _byAssembly = new(StringComparer.Ordinal);

    /// <summary>For each top-level type of an assembly in the test's output directory, the namespaces of the same assembly its code names.</summary>
    /// <param name="assembly">The assembly's short name.</param>
    /// <returns>Keyed by the type's namespace-qualified name without generic arity (<see cref="TypeNames.Qualified"/>).</returns>
    public static ILookup<string, string> Of(string assembly) => _byAssembly.GetOrAdd(assembly, Read);

    private static ILookup<string, string> Read(string assembly)
    {
        using var module = ModuleDefinition.ReadModule(Path.Combine(AppContext.BaseDirectory, assembly + ".dll"));
        return module.GetTypes()
            .SelectMany(type => type.Methods.Where(m => m.HasBody).SelectMany(m => m.Body.Instructions)
                .SelectMany(Named)
                .Select(Outermost)
                .Where(target => target.Scope == module)
                .Select(target => (From: Name(Outermost(type)), To: target.Namespace)))
            .Distinct()
            .ToLookup(e => e.From, e => e.To, StringComparer.Ordinal);
    }

    // Every type an instruction names: a method's or field's owner, a type operand, and the generic arguments of each.
    internal static IEnumerable<TypeReference> Named(Instruction instruction) => instruction.Operand switch
    {
        GenericInstanceMethod generic => [.. Unwrapped(generic.DeclaringType), .. generic.GenericArguments.SelectMany(Unwrapped)],
        MethodReference method => Unwrapped(method.DeclaringType),
        FieldReference field => Unwrapped(field.DeclaringType),
        TypeReference type => Unwrapped(type),
        _ => [],
    };

    private static IEnumerable<TypeReference> Unwrapped(TypeReference type) => type switch
    {
        GenericParameter => [],
        GenericInstanceType generic => [.. Unwrapped(generic.ElementType), .. generic.GenericArguments.SelectMany(Unwrapped)],
        TypeSpecification spec => Unwrapped(spec.ElementType),
        _ => [type],
    };

    internal static TypeReference Outermost(TypeReference type) => type.DeclaringType is { } outer ? Outermost(outer) : type;

    private static string Name(TypeReference type)
    {
        var tick = type.Name.IndexOf('`', StringComparison.Ordinal);
        var name = tick < 0 ? type.Name : type.Name[..tick];
        return type.Namespace.Length == 0 ? name : $"{type.Namespace}.{name}";
    }
}
