using System.Reflection;
using System.Runtime.CompilerServices;

namespace Aw.Architecture.Tests.Rules;

/// <summary>One place in a method body that calls, constructs or names a method.</summary>
/// <param name="Caller">The method whose body holds it.</param>
/// <param name="Callee">The method called, the constructor constructed, or the method a delegate or an expression tree takes.</param>
/// <param name="InExpression">The body only names the method (ldtoken), as an expression tree does: who runs the tree decides whether it is called.</param>
/// <param name="LastConstant">The constant int, bool or enum passed as the last argument on every path to the call; null when it is not one constant.</param>
public sealed record IlCall(MethodBase Caller, MethodBase Callee, bool InExpression, int? LastConstant)
{
    private const int ContinueOnCapturedContext = (int)ConfigureAwaitOptions.ContinueOnCapturedContext;

    private static readonly HashSet<Type> _awaitables =
    [
        typeof(Task), typeof(Task<>), typeof(ValueTask), typeof(ValueTask<>), typeof(TaskAsyncEnumerableExtensions), typeof(ConfiguredCancelableAsyncEnumerable<>),
    ];

    /// <summary>The type that declares the callee; the definition of a generic one.</summary>
    public Type? DeclaringType => Callee.DeclaringType is { IsGenericType: true } generic ? generic.GetGenericTypeDefinition() : Callee.DeclaringType;

    /// <summary>The last argument is the constant true.</summary>
    public bool ConstantTrueArgument => LastConstant == 1;

    /// <summary>The last argument is a constant ConfigureAwaitOptions that has ContinueOnCapturedContext.</summary>
    public bool CapturesContextOption => LastConstant is { } options && (options & ContinueOnCapturedContext) != 0;

    /// <summary>It is the ConfigureAwait of a task, a value task, an async stream or an async disposable; another type's method of that name is not.</summary>
    public bool ConfiguresAwait => string.Equals(Callee.Name, "ConfigureAwait", StringComparison.Ordinal) && DeclaringType is { } type && _awaitables.Contains(type);

    /// <summary>The callee's last parameter is a ConfigureAwaitOptions, not a bool.</summary>
    public bool TakesOptions => Callee.GetParameters() is [.., { } last] && last.ParameterType == typeof(ConfigureAwaitOptions);
}
