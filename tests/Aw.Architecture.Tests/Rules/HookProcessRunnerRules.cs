using System.Diagnostics;

namespace Aw.Architecture.Tests.Rules;

/// <summary>
/// Enforces that every <see cref="ProcessStartInfo"/> site in 'Aw.Hooks.*' uses 'ArgumentList'
/// (never 'ProcessStartInfo.Arguments' string concatenation or the two-arg '(fileName, arguments)'
/// constructor) and explicitly sets 'UseShellExecute = false'.
/// </summary>
public static class HookProcessRunnerRules
{
    /// <summary>A type in Aw.Hooks.* violates safe child-process construction.</summary>
    public const string Id = "ARCH-HOOK-PROC-001";

    /// <summary>Checks every non-nested type in scope that constructs <see cref="ProcessStartInfo"/>.</summary>
    /// <param name="types">The types to inspect.</param>
    /// <returns>One violation per offending site.</returns>
    public static IReadOnlyList<Violation> Check(IEnumerable<Type> types)
    {
        ArgumentNullException.ThrowIfNull(types);
        var violations = new List<Violation>();
        foreach (var type in types)
        {
            CheckType(type, violations);
        }

        return violations;
    }

    private static void CheckType(Type type, List<Violation> violations)
    {
        if (type.IsNested || type.Name == "<Module>" || !IlScan.ConstructedTypes(type).Contains(typeof(ProcessStartInfo)))
        {
            return;
        }

        var calls = IlScan.Bodies(type).SelectMany(IlScan.Calls).ToList();
        if (UsesConcatenatedArguments(calls))
        {
            violations.Add(new Violation(
                Id,
                $"{type.FullName} sets ProcessStartInfo.Arguments instead of ArgumentList",
                "pass discrete arguments through ProcessStartInfo.ArgumentList only (never string concatenation)"));
        }

        if (!UsesArgumentList(calls))
        {
            violations.Add(new Violation(
                Id,
                $"{type.FullName} constructs ProcessStartInfo without ArgumentList",
                "populate ProcessStartInfo.ArgumentList in the IProcessRunner implementation"));
        }

        if (!SetsUseShellExecuteFalse(calls))
        {
            violations.Add(new Violation(
                Id,
                $"{type.FullName} constructs ProcessStartInfo without setting UseShellExecute = false",
                "set UseShellExecute = false explicitly on every ProcessStartInfo"));
        }
    }

    private static bool UsesConcatenatedArguments(IReadOnlyList<IlCall> calls) =>
        calls.Any(static c =>
            c.Callee.DeclaringType == typeof(ProcessStartInfo)
            && (c.Callee.Name == "set_Arguments"
                || (c.Callee.IsConstructor && c.Callee.GetParameters().Length >= 2)));

    private static bool UsesArgumentList(IReadOnlyList<IlCall> calls) =>
        calls.Any(static c =>
            c.Callee.DeclaringType == typeof(ProcessStartInfo)
            && c.Callee.Name == "get_ArgumentList");

    private static bool SetsUseShellExecuteFalse(IReadOnlyList<IlCall> calls) =>
        calls.Any(static c =>
            c.Callee.DeclaringType == typeof(ProcessStartInfo)
            && c.Callee.Name == "set_UseShellExecute"
            && c.LastConstant == 0);
}
