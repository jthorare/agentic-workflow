using System.Reflection;

namespace Aw.Architecture.Tests.Rules;

/// <summary>The name a person wrote for a method the compiler made: a state machine, a lambda or a local function is named after its method.</summary>
internal static class MemberNames
{
    /// <summary>The method with its types, for example "GraphAgentLoop.Run" or "PlantedWorkflow.Helper.Wait".</summary>
    /// <param name="method">The method.</param>
    /// <returns>The name.</returns>
    public static string Of(MethodBase method)
    {
        var types = Owners(method).Reverse().ToList();
        var written = types.Where(static t => !t.Name.StartsWith('<')).Select(static t => t.Name);
        var member = Between(method.Name) ?? types.Select(static t => Between(t.Name)).LastOrDefault(static n => n is not null) ?? method.Name.TrimStart('.');
        return string.Join('.', written.Append(member));
    }

    /// <summary>Whether the compiler made the method, or a type it sits in.</summary>
    /// <param name="method">The method.</param>
    /// <returns>True for a closure, a state machine, a lambda or a local function.</returns>
    public static bool IsGenerated(MethodBase method) => method.Name.StartsWith('<') || Owners(method).Any(static t => t.Name.StartsWith('<'));

    private static IEnumerable<Type> Owners(MethodBase method)
    {
        for (var owner = method.DeclaringType; owner is not null; owner = owner.DeclaringType)
        {
            yield return owner;
        }
    }

    // "<RunAsync>d__3" -> "RunAsync", "<<Outer>b__0>d" -> "Outer"; null when the name has no such part, as in "<>c".
    private static string? Between(string name)
    {
        var inner = name.TrimStart('<');
        var end = inner.IndexOf('>', StringComparison.Ordinal);
        return inner.Length < name.Length && end > 0 ? inner[..end] : null;
    }
}
