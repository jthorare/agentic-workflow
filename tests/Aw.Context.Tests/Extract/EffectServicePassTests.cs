using Aw.Context.Core.Engine;
using Aw.Context.Core.Extract;
using Aw.Context.Testing.Fixtures;

namespace Aw.Context.Tests.Extract;

/// <summary>The Effect service pass (issue 2983, scoping spec 5.1 item 2) on the Effect-shaped fixture.</summary>
public sealed class EffectServicePassTests
{
    private const string Sql = "thing:service/effect/sql/sqlclient";
    private const string Logger = "thing:service/effect/logger";
    private const string Metrics = "thing:service/effect/metrics";
    private const string Cache = "thing:service/effect/cache";

    private static readonly ContextRepoName _repo = ContextRepoName.From("effect-fixture");

    private static ExtractedMap Run() => EffectServicePass.Run(_repo, EffectBarrelRepo.Files);

    private static string[] Edges(string type) => [.. Run().Edges.Where(e => string.Equals(e.Type.ToString(), type, StringComparison.Ordinal)).Select(e => $"{e.From.Name} -> {e.To.Value}")];

    [Fact, Trait("Lane", "unit")]
    public void A_Context_Service_definition_provides_a_service_node_with_its_id()
    {
        var map = Run();

        var node = Assert.Single(map.Nodes, n => string.Equals(n.Key.Value, Sql, StringComparison.Ordinal));
        Assert.Equal("effect/sql/SqlClient", node.Label);
        Assert.Contains($"{EffectBarrelRepo.Service} -> {Sql}", Edges("Provides"), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_Context_Tag_and_GenericTag_and_Effect_Service_class_do_too()
    {
        var provides = Edges("Provides");

        Assert.Contains($"{EffectBarrelRepo.Services} -> {Logger}", provides, StringComparer.Ordinal);
        Assert.Contains($"{EffectBarrelRepo.Services} -> {Metrics}", provides, StringComparer.Ordinal);
        Assert.Contains($"{EffectBarrelRepo.Services} -> {Cache}", provides, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_yield_star_of_an_imported_tag_uses_the_service()
    {
        var uses = Edges("Uses");

        Assert.Contains($"{EffectBarrelRepo.YieldsLogger} -> {Logger}", uses, StringComparer.Ordinal);   // the tag comes through the package root barrel
        Assert.Contains($"packages/app/src/bySubpath.ts -> {Sql}", uses, StringComparer.Ordinal);   // a namespace re-exported by a subpath barrel
        Assert.Contains($"packages/app/src/byRename.ts -> {Sql}", uses, StringComparer.Ordinal);   // renamed on import
        Assert.Contains($"packages/app/src/byNamespaceOfBarrel.ts -> {Sql}", uses, StringComparer.Ordinal);   // Ns.Member.Member
        Assert.Contains($"packages/app/src/byNamespaceOfFile.ts -> {Sql}", uses, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_pipe_and_flatMap_of_the_tag_use_it()
    {
        var uses = Edges("Uses");

        Assert.Contains($"{EffectBarrelRepo.PipesTags} -> {Metrics}", uses, StringComparer.Ordinal);   // Effect.flatMap(Metrics, ...)
        Assert.Contains($"{EffectBarrelRepo.PipesTags} -> {Cache}", uses, StringComparer.Ordinal);   // pipe(Cache, ...)
    }

    [Fact, Trait("Lane", "unit")]
    public void A_name_that_is_not_a_tag_makes_no_edge() =>
        Assert.DoesNotContain(Run().Edges, e => string.Equals(e.From.Value, "code:" + EffectBarrelRepo.NotTags, StringComparison.Ordinal));   // Clock.now is no tag, Missing is not imported

    [Fact, Trait("Lane", "unit")]
    public void Text_in_comments_and_strings_makes_no_edge() =>
        Assert.DoesNotContain(Run().Edges, e => string.Equals(e.From.Value, "code:" + EffectBarrelRepo.OnlyText, StringComparison.Ordinal));
}
