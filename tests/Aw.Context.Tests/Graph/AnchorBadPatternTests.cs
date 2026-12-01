using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.History;
using Aw.Context.Core.Lenses;
using Aw.Context.Core.Map;
using Aw.Context.Core.ScopeGraph;
using Aw.Context.Tests.Map;
using Aw.Kernel.Testing;

namespace Aw.Context.Tests.Graph;

/// <summary>A bad 'context.scrub.extraPatterns' entry refuses every anchored read with SND-CONTEXT-001, a valid key or not (#4674): the scrubbers are built before the anchor is looked at.</summary>
[Lane(TestLane.Unit)]
public sealed class AnchorBadPatternTests : IDisposable
{
    private const string Key = "feature:tabs.tab-manager";
    private readonly MapWorld _world = new();

    public void Dispose() => _world.Dispose();

    public static TheoryData<string> Paths => ["history", "lens set", "code", "scope graph"];

    private static ContextScope Scope => MapWorld.HumanWith("""{"scrub":{"extraPatterns":[{"id":"x","pattern":"("}]}}""");

    private async Task<string> RefusalCode(string path)
    {
        var scope = Scope;
        return path switch
        {
            "history" => (await _world.Engine.History([Key], HistoryWindow.Of(since: null, before: null).Value, MapRead.Current, scope, MapWorld.None)).Error.Code,
            "lens set" => (await _world.Engine.LensesOf([Key, Key], MapRead.Current, depth: null, scope, MapWorld.None)).Error.Code,
            "code" => (await _world.Engine.Code([Key], draft: false, mapVersion: null, scope, MapWorld.None)).Error.Code,
            "scope graph" => (await _world.Engine.ScopeGraph(new ScopeGraphQuery([Key], MapRead.Current, new LensRange(1, Hops: null), Brief: null, MaxNodes: 400, MaxBytes: 300_000), scope, MapWorld.None)).Error.Code,
            _ => throw new ArgumentOutOfRangeException(nameof(path), path, "unknown path"),
        };
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task A_bad_extra_pattern_refuses_a_valid_anchor_with_SND_CONTEXT_001(string path)
    {
        _ = await _world.ImportYaml(MapWorld.TabsMap);

        Assert.Equal(ContextErrors.SettingsInvalid.Code, await RefusalCode(path));
    }
}
