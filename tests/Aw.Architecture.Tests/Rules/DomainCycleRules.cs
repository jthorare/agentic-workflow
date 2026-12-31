using Mono.Cecil;

namespace Aw.Architecture.Tests.Rules;

/// <summary>Check the order of Sindri domains across projects and subnamespaces, including calls inside async state machines.</summary>
internal static class DomainCycleRules
{
    private const string Prefix = "Aw.Sindri.";

    internal static IEnumerable<string> Violations(IEnumerable<Edge> edges)
    {
        var declared = edges.Where(static e => Forbidden(TypeNames.NamespaceOf(e.Origin), TypeNames.NamespaceOf(e.Target), TypeNames.TopLevel(e.Target), TypeNames.TopLevel(e.Origin)))
            .Select(static e => e.Text);
        return declared.Concat(Calls()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
    }

    internal static bool Forbidden(string from, string to, string target, string origin = "")
    {
        if (!from.StartsWith(Prefix, StringComparison.Ordinal) || !to.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        if (from.StartsWith("Aw.Sindri.Host.Sandbox", StringComparison.Ordinal) && Domain(to) == "Views")
        {
            return true;
        }

        if (from.StartsWith("Aw.Sindri.Host", StringComparison.Ordinal))
        {
            return false;
        }

        var source = Domain(from);
        var destination = Domain(to);
        return (source == "Sandbox" && destination is "Launch" or "Launches" or "Confinement")
            || (source is "Launch" or "Launches" && destination == "Confinement")
            || (destination == "Boards" && source != "Boards" && !RegistersBoards(from, origin))
            || (source == "Boards" && target is "SqliteLedger" or "IViewReader" or "ILedgerStore" or "ILauncher" or "ILaunchFiles")
            || (source == "CardContracts" && destination is "Launch" or "Launches" or "Sandbox" or "Profile" or "Views" or "Reviews");
    }

    private static bool RegistersBoards(string from, string origin) =>
        (from == "Aw.Sindri.Core.Registration" && origin == "SindriCoreServiceCollectionExtensions")
        || (from == "Aw.Sindri.Features" && origin is "BoardsServiceCollectionExtensions" or "WorktreeServiceCollectionExtensions");

    private static string Domain(string name) => name.Split('.').ElementAtOrDefault(3) ?? string.Empty;

    private static IEnumerable<string> Calls()
    {
        foreach (var layer in new[] { "Core", "Features", "Infrastructure", "Workflows", "Host" })
        {
            using var module = ModuleDefinition.ReadModule(Path.Combine(AppContext.BaseDirectory, Solution.AssemblyOf(Prefix + layer) + ".dll"));
            foreach (var type in module.GetTypes())
            {
                var source = IlReferences.Outermost(type);
                var instructions = type.Methods.Where(static m => m.HasBody).SelectMany(static m => m.Body.Instructions);
                foreach (var target in instructions.SelectMany(IlReferences.Named).Select(IlReferences.Outermost))
                {
                    if (Forbidden(source.Namespace, target.Namespace, target.Name, source.Name))
                    {
                        yield return $"{source.FullName} -> {target.FullName}";
                    }
                }
            }
        }
    }
}
