using System.Reflection;
using System.Reflection.Emit;

namespace Aw.Architecture.Tests.Rules;

/// <summary>
/// What method bodies load and call, read from their decoded IL: the string literals (ldstr), the methods called (call, callvirt, newobj) and the methods named by a
/// delegate (ldftn) or an expression tree (ldtoken). A token that does not resolve throws: a call the scan cannot read is never passed over in silence.
/// </summary>
public static class IlScan
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    private static readonly HashSet<OpCode> _calls = [OpCodes.Call, OpCodes.Callvirt, OpCodes.Newobj];
    private static readonly HashSet<OpCode> _named = [.. _calls, OpCodes.Ldftn, OpCodes.Ldvirtftn];
    private static readonly HashSet<OpCode> _statics = [OpCodes.Ldsfld, OpCodes.Ldsflda, OpCodes.Stsfld];

    /// <summary>The string literals the type's methods, constructors and nested types (closures, state machines) load.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The literals.</returns>
    public static IReadOnlySet<string> Literals(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return Bodies(type).SelectMany(static m => Decoded(m).Where(static i => i.Code == OpCodes.Ldstr).Select(i => m.Module.ResolveString(i.Token)))
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The declaring types of the methods the type's bodies call or construct.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The declaring types.</returns>
    public static IReadOnlySet<Type> CalledTypes(Type type) => CalledMethods(type).Select(static m => m.DeclaringType).OfType<Type>().ToHashSet();

    /// <summary>The methods the type's bodies (and nested types: closures, state machines) call with call, callvirt or newobj.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The called methods.</returns>
    public static IReadOnlySet<MethodBase> CalledMethods(Type type) => Methods(type, _calls);

    /// <summary>The declaring types of the constructors the type's bodies call with newobj (only construction, not other calls on the type).</summary>
    /// <param name="type">The type.</param>
    /// <returns>The constructed types.</returns>
    public static IReadOnlySet<Type> ConstructedTypes(Type type) => Methods(type, [OpCodes.Newobj]).Select(static m => m.DeclaringType).OfType<Type>().ToHashSet();

    /// <summary>The methods, constructors and accessors with a body that the type and its nested types declare.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The methods.</returns>
    public static IEnumerable<MethodBase> Bodies(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return type.GetMembers(Declared).OfType<MethodBase>().Where(static m => m.GetMethodBody() is not null)
            .Concat(type.GetNestedTypes(Declared).SelectMany(Bodies));
    }

    /// <summary>Every call, construction, delegate target and expression-tree method in one method's own body.</summary>
    /// <param name="caller">The method.</param>
    /// <returns>One per place in the body.</returns>
    public static IReadOnlyList<IlCall> Calls(MethodBase caller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var body = Decoded(caller);
        var targets = body.SelectMany(static i => i.Targets).ToHashSet();
        var found = new List<IlCall>();
        for (var i = 0; i < body.Count; i++)
        {
            var isToken = body[i].Code == OpCodes.Ldtoken;
            if ((isToken || _named.Contains(body[i].Code)) && Member(caller, body[i].Token) is MethodBase callee)
            {
                found.Add(new IlCall(caller, callee, isToken, _calls.Contains(body[i].Code) ? ConstantBefore(body, i, targets) : null));
            }
        }

        return found;
    }

    /// <summary>The types whose static fields the method's own body reads or writes: the first use runs their static constructor.</summary>
    /// <param name="caller">The method.</param>
    /// <returns>The types.</returns>
    public static IEnumerable<Type> StaticFieldOwners(MethodBase caller)
    {
        ArgumentNullException.ThrowIfNull(caller);
        return Decoded(caller).Where(static i => _statics.Contains(i.Code)).Select(i => Member(caller, i.Token).DeclaringType).OfType<Type>().Distinct();
    }

    private static HashSet<MethodBase> Methods(Type type, HashSet<OpCode> codes)
    {
        ArgumentNullException.ThrowIfNull(type);
        return [.. Bodies(type).SelectMany(m => Decoded(m).Where(i => codes.Contains(i.Code)).Select(i => Member(m, i.Token))).OfType<MethodBase>()];
    }

    // The constant pushed right before the call. A Debug build puts nops between the two, so they are skipped. A jump that lands on the call, or on such a nop, brings another value:
    // then the argument is not one constant.
    private static int? ConstantBefore(IReadOnlyList<IlInstruction> body, int call, HashSet<int> targets)
    {
        var at = call;
        do
        {
            if (at == 0 || targets.Contains(body[at].Offset))
            {
                return null;
            }

            at--;
        }
        while (body[at].Code == OpCodes.Nop);

        return body[at].Constant;
    }

    private static IReadOnlyList<IlInstruction> Decoded(MethodBase method) => method.GetMethodBody()?.GetILAsByteArray() is { } il ? IlDecoder.Decode(il) : [];

    private static MemberInfo Member(MethodBase method, int token)
    {
        var typeArguments = method.DeclaringType is { IsGenericType: true } type ? type.GetGenericArguments() : null;
        var methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        try
        {
            return method.Module.ResolveMember(token, typeArguments, methodArguments) ?? throw Unresolved(method, token, inner: null);
        }
        catch (Exception e) when (e is ArgumentException or BadImageFormatException or NotSupportedException or TypeLoadException or FileNotFoundException or MissingMemberException)
        {
            throw Unresolved(method, token, e);
        }
    }

    private static InvalidOperationException Unresolved(MethodBase method, int token, Exception? inner) =>
        new($"the IL scan cannot resolve token 0x{token:X8} in {method.DeclaringType?.FullName}.{method.Name}, so it cannot tell what that calls", inner);
}
