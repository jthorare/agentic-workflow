namespace Aw.Architecture.Tests.Rules;

/// <summary>Enforce the dependency order across projects, including subnamespaces hidden by the per-assembly cycle rule.</summary>
internal static class DomainCycleRules
{
    internal static IEnumerable<string> Violations(IEnumerable<Edge> edges) =>
        edges.Where(static e => Forbidden(TypeNames.NamespaceOf(e.Origin), TypeNames.NamespaceOf(e.Target), TypeNames.TopLevel(e.Target)))
            .Select(static e => e.Text).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);

    internal static bool Forbidden(string from, string to, string target)
    {
        if (!from.StartsWith("Aw.Sindri.", StringComparison.Ordinal) || from.StartsWith("Aw.Sindri.Host", StringComparison.Ordinal))
        {
            return false;
        }

        var source = Domain(from);
        var destination = Domain(to);
        return (source == "Sandbox" && destination is "Launch" or "Launches")
            || (source != "Boards" && destination == "Boards" && !from.EndsWith(".Registration", StringComparison.Ordinal))
            || (source == "Boards" && target is "SqliteLedger" or "IViewReader" or "ILedgerStore");
    }

    private static string Domain(string name) => name.Split('.').ElementAtOrDefault(3) ?? string.Empty;
}
