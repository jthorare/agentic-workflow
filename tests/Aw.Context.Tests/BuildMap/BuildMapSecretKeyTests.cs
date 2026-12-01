using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Testing.Code;
using Aw.Context.Testing.Engine;
using Aw.Context.Testing.Extract;
using Aw.Context.Tests.Map;

namespace Aw.Context.Tests.BuildMap;

/// <summary>#4842: the map build leaves out a node whose key the scrubber would redact or block, with its edges, and counts it; the key text is reported nowhere.</summary>
[Trait("Lane", "unit")]
public sealed class BuildMapSecretKeyTests : IDisposable
{
    private const string SecretPath = "src/" + FakeScrubber.Secret + "/commands.ts";
    private const string BlockedPath = "src/" + FakeScrubber.BlockMe + "/commands.ts";
    private const string Registers = "register({ id: \"close-pane\", title: \"Close pane\" });";
    private static readonly NodeKey _secretNode = NodeKey.From("code:" + SecretPath);
    private static readonly NodeKey _blockedNode = NodeKey.From("code:" + BlockedPath);
    private readonly List<MapWorld> _worlds = [];

    public void Dispose()
    {
        foreach (var world in _worlds)
        {
            world.Dispose();
        }
    }

    [Fact]
    public async Task A_code_path_the_scrubber_redacts_is_not_saved_in_the_draft()
    {
        var (_, draft) = await Build(SecretPath);

        Assert.Null(draft.Graph.Nodes.FirstOrDefault(n => n.Key.Value == _secretNode.Value));
        Assert.DoesNotContain(draft.Graph.Nodes, n => n.Key.Value.Contains(FakeScrubber.Secret, StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_edges_at_a_dropped_node_are_gone_too_so_every_edge_end_still_exists()
    {
        var (_, draft) = await Build(SecretPath);

        Assert.DoesNotContain(draft.Graph.Edges, e => e.From.Value == _secretNode.Value || e.To.Value == _secretNode.Value);
        var keys = draft.Graph.Nodes.Select(n => n.Key.Value).ToHashSet(StringComparer.Ordinal);
        Assert.All(draft.Graph.Edges, e => Assert.True(keys.Contains(e.From.Value) && keys.Contains(e.To.Value), $"{e.Type} edge has an end that is not a node"));
    }

    [Fact]
    public async Task The_report_counts_one_dropped_key_and_never_holds_its_text()
    {
        var (report, _) = await Build(SecretPath);

        Assert.Equal(1, report.SecretKeysDropped);
        var everything = string.Join('\n', report.Degraded.Concat(report.Notes).Append(report.ToString()));
        Assert.DoesNotContain(FakeScrubber.Secret, everything, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_the_scrubber_blocks_is_dropped_too()
    {
        var (report, draft) = await Build(BlockedPath);

        Assert.Equal(1, report.SecretKeysDropped);
        Assert.Null(draft.Graph.Nodes.FirstOrDefault(n => n.Key.Value == _blockedNode.Value));
        Assert.DoesNotContain(draft.Graph.Edges, e => e.From.Value == _blockedNode.Value || e.To.Value == _blockedNode.Value);
    }

    [Fact]
    public async Task A_clean_build_reports_zero_and_keeps_its_code_nodes()
    {
        var (report, draft) = await Build("src/commands/more.ts");

        Assert.Equal(0, report.SecretKeysDropped);
        Assert.Contains(draft.Graph.Nodes, n => n.Key.Value == "code:src/commands/more.ts");
    }

    private async Task<(MapBuildReport Report, MapSnapshot Draft)> Build(string extraPath)
    {
        var files = new Dictionary<string, string>(MapWorld.BuildFiles, StringComparer.Ordinal) { [extraPath] = Registers };
        var world = new MapWorld(new FakeRepoReader(MapWorld.Repos[0], MapWorld.Head, files), codeSearch: new FakeCodeSearch(MapWorld.Repos[0], MapWorld.Head, files));
        _worlds.Add(world);
        var report = (await world.Map.BuildMap(progress: null, MapWorld.HumanWith(MapWorld.OnlyFixtureRepo), MapWorld.None)).Value;
        var draft = (await world.Store.Snapshot(draft: true, MapWorld.None)).Value!;
        return (report, draft);
    }
}
