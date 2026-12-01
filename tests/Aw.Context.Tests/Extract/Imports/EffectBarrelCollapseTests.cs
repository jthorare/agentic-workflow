using System.Globalization;
using System.Text.Json;
using Aw.Context.Core.Extract;
using Aw.Context.Testing.Fixtures;

namespace Aw.Context.Tests.Extract.Imports;

/// <summary>Barrel collapse on an Effect-shaped repo (issue 2983, scoping spec 5.1 item 1): a file that uses a name through barrels depends on the file that declares it.</summary>
public sealed class EffectBarrelCollapseTests
{
    private const int MaxHops = 8;

    private static List<string> Targets(IReadOnlyList<RepoFile> files, string from) => [.. ImportEdges.Find(files).Pairs.Where(p => string.Equals(p.From, from, StringComparison.Ordinal)).Select(p => p.To)];

    private static Dictionary<string, string> Key()
    {
        var path = Path.Combine(RepoRoot(), "tests", "fixtures", "code-index", "effect", "barrels.expected.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.GetProperty("consumers").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? string.Empty, StringComparer.Ordinal);
    }

    private static string RepoRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AgenticWorkflow.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("AgenticWorkflow.slnx not found above " + AppContext.BaseDirectory);
    }

    // a chain of barrels b0 -> b1 -> ... -> b<hops> that re-export with a star; the last one declares 'Deep'; 'use.ts' imports it from b0
    private static RepoFile[] Chain(string folder, int hops) =>
    [
        .. Enumerable.Range(0, hops).Select(i => new RepoFile($"{folder}/b{i.ToString(CultureInfo.InvariantCulture)}.ts", $"export * from \"./b{(i + 1).ToString(CultureInfo.InvariantCulture)}.ts\";\n")),
        new($"{folder}/b{hops.ToString(CultureInfo.InvariantCulture)}.ts", "export const Deep = 1;\n"),
        new($"{folder}/use.ts", "import { Deep } from \"./b0.ts\";\n"),
    ];

    [Fact, Trait("Lane", "integration")]
    public void All_yield_star_users_of_a_service_reach_the_defining_file_in_one_hop()
    {
        var key = Key();

        var misses = key.Where(k => !Targets(EffectBarrelRepo.Files, k.Key).Contains(k.Value, StringComparer.Ordinal)).Select(k => k.Key).Order(StringComparer.Ordinal).ToList();

        Assert.True(misses.Count == 0, "no edge to " + EffectBarrelRepo.Service + " from: " + string.Join(", ", misses));
    }

    [Fact, Trait("Lane", "integration")]
    public void No_import_pair_ends_on_a_barrel_when_the_name_has_a_declaring_file()
    {
        var key = Key();

        // a consumer ends on a barrel when it has a pair to a barrel and none to the file that declares its name
        var barrelEnded = key.Count(k => !Targets(EffectBarrelRepo.Files, k.Key).Contains(k.Value, StringComparer.Ordinal));

        Assert.True(barrelEnded * 50 < key.Count, $"{barrelEnded.ToString(CultureInfo.InvariantCulture)} of {key.Count.ToString(CultureInfo.InvariantCulture)} consumers end on a barrel (limit 2%)");
        // an import of the barrel itself, with no name to follow, keeps its pair to the barrel
        Assert.Contains(EffectBarrelRepo.SqlBarrel, Targets(EffectBarrelRepo.Files, EffectBarrelRepo.SideEffectConsumer), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_re_export_cycle_ends_on_the_last_file_reached()
    {
        RepoFile[] files =
        [
            new("cycle/a.ts", "export * from \"./b.ts\";\n"),
            new("cycle/b.ts", "export * from \"./a.ts\";\nexport const Real = 1;\n"),
            new("cycle/real.ts", "import { Real } from \"./a.ts\";\n"),
            new("cycle/ghost.ts", "import { Ghost } from \"./a.ts\";\n"),
        ];

        Assert.Equal(["cycle/a.ts", "cycle/b.ts"], Targets(files, "cycle/real.ts"));   // the walk crosses the cycle once and finds the declaration
        Assert.Equal(["cycle/a.ts"], Targets(files, "cycle/ghost.ts"));   // a name nothing declares ends on the barrel the import names
    }

    [Fact, Trait("Lane", "unit")]
    public void A_chain_of_more_than_eight_barrels_stops_at_the_cap()
    {
        RepoFile[] files = [.. Chain("reach", MaxHops), .. Chain("past", MaxHops + 1)];

        var reach = Targets(files, "reach/use.ts");
        var past = Targets(files, "past/use.ts");

        Assert.Contains("reach/b8.ts", reach, StringComparer.Ordinal);   // 8 re-export hops are followed
        Assert.DoesNotContain("past/b9.ts", past, StringComparer.Ordinal);   // the 9th is not
        Assert.Contains("past/b0.ts", past, StringComparer.Ordinal);   // the import's own barrel stays
    }
}
