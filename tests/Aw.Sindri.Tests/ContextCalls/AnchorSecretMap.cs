using Aw.Context.Testing.Map;

namespace Aw.Sindri.Tests.ContextCalls;

/// <summary>The split-panes map with two more nodes that share one label holding a planted secret, both in the repo's session scope.</summary>
internal static class AnchorSecretMap
{
    internal const string Shared = "Tab groups " + ContextMcpTests.PlantedSecret;
    internal const string Other = "feature:tabs.tab-manager";
    internal static readonly string[] Keys = ["concept:tabs.tab-groups", "concept:tabs.tab-groups-2"];

    internal static string WriteTo(string directory)
    {
        var nodes = string.Concat(Keys.Select(k => $"  - key: {k}\n    label: \"{Shared}\"\n    provenance: deterministic\n"));
        var edges = string.Concat(Keys.Select(k =>
            $"  - from: code:src/tabs/TabManager.ts\n    to: {k}\n    type: implements\n    provenance: deterministic\n    evidence:\n      - key: repo:{FixtureMap.Repo}/src/tabs/TabManager.ts\n"));
        var yaml = FixtureMap.Yaml.Replace("\nedges:\n", "\n" + nodes + "edges:\n" + edges, StringComparison.Ordinal);
        var path = Path.Combine(directory, "anchor-secret-map.yaml");
        File.WriteAllText(path, yaml);
        return path;
    }
}
