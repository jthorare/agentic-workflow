using System.Globalization;
using Aw.Context.Core;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Engine;
using Aw.Context.Tests.Map;

namespace Aw.Context.Tests.ImportMap;

/// <summary>#4840: a node key, alias or decision record the scrubber would redact or block is refused by import and by its preview (SND-CONTEXT-262), before anything is written.</summary>
public sealed class ImportMapKeySecretTests : IDisposable
{
    private const string BadPath = "/maps/secret-key.yaml";
    private readonly MapWorld _world = new();

    public void Dispose() => _world.Dispose();

    [Theory, Trait("Lane", "unit")]
    [InlineData("node")]
    [InlineData("alias")]
    [InlineData("decision")]
    public async Task Import_refuses_a_key_holding_a_scrubbed_string_and_writes_nothing(string place)
    {
        var path = Plant(place, FakeScrubber.Secret);

        var imported = await _world.Map.ImportMap(BadPath, new string('0', 64), MapWorld.Human, MapWorld.None);

        Assert.Equal(ContextErrors.MapKeySecret.Code, imported.Error.Code);
        Assert.Contains($"{path} matches a scrub rule (fake)", imported.Error.Message, StringComparison.Ordinal);
        Assert.Empty((await _world.Store.Versions(MapWorld.None)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_refusal_names_the_key_path_and_never_the_key_text()
    {
        _ = Plant("node", FakeScrubber.Secret);

        var imported = await _world.Map.ImportMap(BadPath, new string('0', 64), MapWorld.Human, MapWorld.None);

        Assert.DoesNotContain(FakeScrubber.Secret, imported.Error.Message, StringComparison.Ordinal);
        Assert.Contains("nothing was written", imported.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Import_refuses_a_key_the_scrubber_blocks()
    {
        var path = Plant("node", FakeScrubber.BlockMe);

        var imported = await _world.Map.ImportMap(BadPath, new string('0', 64), MapWorld.Human, MapWorld.None);

        Assert.Equal(ContextErrors.MapKeySecret.Code, imported.Error.Code);
        Assert.Contains($"{path} matches a scrub rule (blocked)", imported.Error.Message, StringComparison.Ordinal);
        Assert.Empty((await _world.Store.Versions(MapWorld.None)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Preview_refuses_a_secret_key_too()
    {
        _ = Plant("node", FakeScrubber.Secret);

        var preview = await _world.Map.PreviewMap(BadPath, MapWorld.Human, MapWorld.None);

        Assert.Equal(ContextErrors.MapKeySecret.Code, preview.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_key_that_only_looks_close_to_the_secret_still_imports()
    {
        _ = Plant("node", "FAKE-SECRET-123");
        var preview = await _world.Map.PreviewMap(BadPath, MapWorld.Human, MapWorld.None);

        var imported = await _world.Map.ImportMap(BadPath, preview.Value.Hash, MapWorld.Human, MapWorld.None);

        Assert.True(imported.IsSuccess, imported.IsError ? imported.Error.Message : null);
    }

    /// <summary>Puts the fixture map plus one extra entry whose key holds <paramref name="text"/> at <see cref="BadPath"/>; returns the key path the refusal must name.</summary>
    private string Plant(string place, string text)
    {
        var map = Maps.Fixture();
        var key = Maps.Key($"code:src/{text}.ts");
        var (changed, path) = place switch
        {
            "node" => (map with { Nodes = [.. map.Nodes, new GraphNode(key, "Planted")] }, string.Create(CultureInfo.InvariantCulture, $"nodes[{map.Nodes.Count}].key")),
            "alias" => (map with { Aliases = [.. map.Aliases ?? [], new NodeAlias(key, Maps.Key("code:src/layout/PaneResize.ts"))] }, string.Create(CultureInfo.InvariantCulture, $"aliases[{map.Aliases?.Count ?? 0}].alias")),
            "decision" => (map with { Decisions = [.. map.Decisions ?? [], new DecisionRow(RecordKey.From($"linear:issue/{text}"), "a quote", "A wording")] }, string.Create(CultureInfo.InvariantCulture, $"decisions[{map.Decisions?.Count ?? 0}].record")),
            _ => throw new ArgumentOutOfRangeException(nameof(place)),
        };
        _world.Reader.Put(BadPath, changed, $"planted {place} {text}");
        return path;
    }
}
