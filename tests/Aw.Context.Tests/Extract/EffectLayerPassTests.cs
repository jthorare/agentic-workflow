using Aw.Context.Core.Engine;
using Aw.Context.Core.Extract;
using Aw.Context.Testing.Fixtures;

namespace Aw.Context.Tests.Extract;

/// <summary>The Effect layer pass (issue 2983, scoping spec 5.1 item 2): the files that build a layer of a service provide it, and the files that wire layers point at each layer's file.</summary>
public sealed class EffectLayerPassTests
{
    private const string Sql = "thing:service/effect/sql/sqlclient";
    private const string Logger = "thing:service/effect/logger";
    private const string Metrics = "thing:service/effect/metrics";

    private static readonly ContextRepoName _repo = ContextRepoName.From("effect-fixture");

    private static string[] Edges(string type) =>
        [.. EffectServicePass.Run(_repo, EffectBarrelRepo.Files).Edges.Where(e => string.Equals(e.Type.ToString(), type, StringComparison.Ordinal)).Select(e => $"{e.From.Name} -> {e.To.Value}")];

    [Fact, Trait("Lane", "unit")]
    public void A_Layer_effect_of_a_tag_implements_the_service()
    {
        var provides = Edges("Provides");

        Assert.Contains($"{EffectBarrelRepo.Layers} -> {Logger}", provides, StringComparer.Ordinal);   // Layer.succeed(Logger, ...) and Context.make(Logger, ...)
        Assert.Contains($"{EffectBarrelRepo.Layers} -> {Metrics}", provides, StringComparer.Ordinal);   // Layer.effect(Metrics, ...)
    }

    [Fact, Trait("Lane", "unit")]
    public void Layer_provide_wires_the_two_layers()
    {
        var wires = Edges("LayerWires");

        Assert.Contains($"{EffectBarrelRepo.Wiring} -> {EffectBarrelRepo.Layers}", wires, StringComparer.Ordinal);   // Layer.provide(LoggerLive) and a mergeAll of MetricsLive: one edge
        Assert.Contains($"{EffectBarrelRepo.Wiring} -> {EffectBarrelRepo.PgDriver}", wires, StringComparer.Ordinal);   // Layer.mergeAll(..., Pg.layer) through a namespace import
        Assert.Equal(2, wires.Count(w => w.StartsWith(EffectBarrelRepo.Wiring, StringComparison.Ordinal)));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_name_that_is_not_a_layer_makes_no_wire() =>
        Assert.DoesNotContain(Edges("LayerWires"), w => w.StartsWith(EffectBarrelRepo.NotLayers, StringComparison.Ordinal));   // Clock.now declares no layer, Missing is not imported

    [Fact, Trait("Lane", "unit")]
    public void Ten_driver_layers_of_one_service_all_implement_it()
    {
        var provides = Edges("Provides");

        Assert.Equal(10, EffectBarrelRepo.DriverFiles.Count);
        var missing = EffectBarrelRepo.DriverFiles.Where(d => !provides.Contains($"{d} -> {Sql}", StringComparer.Ordinal)).ToList();
        Assert.True(missing.Count == 0, "no provides edge to the service from: " + string.Join(", ", missing));
    }
}
