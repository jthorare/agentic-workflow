using Mono.Cecil;

namespace Aw.Architecture.Tests.Rules;

/// <summary>Check the order of Sindri domains across projects and subnamespaces, including calls inside async state machines.</summary>
internal static class DomainCycleRules
{
    private const string Prefix = "Aw.Sindri.";

    // The wire records (ARCH-CONTRACT-001) reference no server project, so nothing that reads them can close a cycle.
    private const string Contracts = "Aw.Sindri.Contracts.";

    private static readonly string[] _programs = ["Aw.Sindri.Host", "Aw.Sindri.Client", "Aw.Sindri.Cli"];
    private static readonly HashSet<string> _launch = new(StringComparer.Ordinal) { "Launch", "Launches" };
    private static readonly HashSet<string> _boardInternals = new(StringComparer.Ordinal) { "SqliteLedger", "IViewReader", "ILedgerStore", "ILauncher", "ILaunchFiles" };
    private static readonly HashSet<string> _cardDependencies = new(StringComparer.Ordinal) { "Launch", "Launches", "Sandbox", "Profile", "Views", "Reviews" };

    private static readonly HashSet<string> _featureRegistrations = new(StringComparer.Ordinal)
    {
        "BoardsServiceCollectionExtensions", "WorktreeServiceCollectionExtensions", "FixProofServiceCollectionExtensions",
    };

    internal static IEnumerable<string> Violations(IEnumerable<Edge> edges)
    {
        var declared = edges.Where(static e => Forbidden(TypeNames.NamespaceOf(e.Origin), TypeNames.NamespaceOf(e.Target), TypeNames.TopLevel(e.Target), TypeNames.TopLevel(e.Origin)))
            .Select(static e => e.Text);
        return declared.Concat(Calls()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
    }

    internal static bool Forbidden(string from, string to, string target, string origin = "")
    {
        if (!from.StartsWith(Prefix, StringComparison.Ordinal) || !to.StartsWith(Prefix, StringComparison.Ordinal) || to.StartsWith(Contracts, StringComparison.Ordinal))
        {
            return false;
        }

        if (from.StartsWith("Aw.Sindri.Host.Sandbox", StringComparison.Ordinal) && Domain(to) == "Views")
        {
            return true;
        }

        // The two programs and the client library they share sit above every domain.
        if (_programs.Any(program => from.StartsWith(program, StringComparison.Ordinal)))
        {
            return false;
        }

        var source = Domain(from);
        var destination = Domain(to);
        return destination == "Boards"
            ? source != "Boards" && !RegistersBoards(from, origin, to)
            : Reverse(source, destination, target);
    }

    private static bool Reverse(string source, string destination, string target) =>
        (source == "Sandbox" && _launch.Contains(destination))
        || (destination == "Confinement" && (source == "Sandbox" || _launch.Contains(source)))
        || (source == "Boards" && _boardInternals.Contains(target))
        || (source == "CardContracts" && _cardDependencies.Contains(destination));

    // Composition names the concrete implementations. Application callers must use their interfaces.
    private static bool RegistersBoards(string from, string origin, string to) =>
        (from == "Aw.Sindri.Core.Registration" && origin == "SindriCoreServiceCollectionExtensions")
        || (from == "Aw.Sindri.Infrastructure.Registration" && origin == "SindriInfrastructureServiceCollectionExtensions")
        || (from == "Aw.Sindri.Features" && _featureRegistrations.Contains(origin))
        || (from == "Aw.Sindri.Features" && origin == "GeneratedServiceCollectionExtensions" && to.StartsWith("Aw.Sindri.Features.", StringComparison.Ordinal));

    private static string Domain(string name) => name.Split('.').ElementAtOrDefault(3) ?? string.Empty;

    private static IEnumerable<string> Calls()
    {
        foreach (var layer in new[] { "Core", "Features", "Infrastructure", "Workflows", "Host", "Client", "Cli" })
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
