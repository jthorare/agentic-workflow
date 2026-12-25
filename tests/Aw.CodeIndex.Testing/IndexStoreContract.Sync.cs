using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Xunit;

namespace Aw.CodeIndex.Testing;

// why: one new method with a much-called name changes the candidate count of every site that calls that name. Deleting and re-adding those rows was most of what a small merge wrote (issue 6417).
public abstract partial class IndexStoreContract
{
    /// <summary>A site whose targets stay and whose candidate count changes keeps its rows: they get the new count, in the same order.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Syncing_edges_updates_a_site_whose_candidate_count_alone_changed()
    {
        var store = Create();
        var caller = SymbolOf("src/A.cs", "A.Run");
        var near = SymbolOf("src/B.cs", "B.Helper");
        var far = SymbolOf("src/C.cs", "C.Helper");
        var build = await Begin(store, incremental: false);
        await using (build)
        {
            Succeeds(await build.WriteFiles([FileOf("src/A.cs", caller), FileOf("src/B.cs", near), FileOf("src/C.cs", far)], _none), "writing");
            var first = Ok(await build.SyncEdges(EdgeBasis.Syntax, [.. Ambiguous(caller, [near, far], candidates: 2), CallEdge(caller, near, line: 9)], _none), "the first sync");
            var counted = Ok(await build.SyncEdges(EdgeBasis.Syntax, [.. Ambiguous(caller, [near, far], candidates: 3), CallEdge(caller, near, line: 9)], _none), "one more symbol has the name");
            var same = Ok(await build.SyncEdges(EdgeBasis.Syntax, [.. Ambiguous(caller, [near, far], candidates: 3), CallEdge(caller, near, line: 9)], _none), "the same again");

            Expect.That(first == new EdgeSync(0, 3), "the first sync adds every row");
            Expect.That(counted == new EdgeSync(0, 0, 2), "a new count removes and adds no row, and updates the site's two");
            Expect.That(same == new EdgeSync(0, 0), "an unchanged resolve writes nothing");
            Succeeds(await build.Publish(Meta(), _none), "publishing");
        }

        var reader = await Reader(store);
        await using (reader)
        {
            var walk = Ok(await reader.Walk(caller.Ref, CallDirection.Callees, CallDepth.One, includeImplementations: false, _none), "walking");
            var site = walk.Edges.Where(static e => e.Line == 3).ToList();
            Expect.That(site.Select(static e => e.Other?.Ref).SequenceEqual([near.Ref, far.Ref]), "the site keeps its targets in rank order");
            Expect.That(site.TrueForAll(static e => e is { Candidates: 3, Confidence: Confidence.Ambiguous }), "every row of the site carries the new count");
            Expect.That(walk.Edges.Single(static e => e.Line == 9).Candidates == 1, "another site keeps its count");
        }
    }

    /// <summary>One sync that gives one site a new count and another site a new target leaves both as clearing and adding would have: a reader never sees the count without the rest.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Syncing_edges_writes_a_new_count_together_with_the_rows_that_changed()
    {
        var store = Create();
        var caller = SymbolOf("src/A.cs", "A.Run");
        var near = SymbolOf("src/B.cs", "B.Helper");
        var far = SymbolOf("src/C.cs", "C.Helper");
        var build = await Begin(store, incremental: false);
        await using (build)
        {
            Succeeds(await build.WriteFiles([FileOf("src/A.cs", caller), FileOf("src/B.cs", near), FileOf("src/C.cs", far)], _none), "writing");
            _ = Ok(await build.SyncEdges(EdgeBasis.Syntax, [.. Ambiguous(caller, [near, far], candidates: 2), .. Ambiguous(caller, [near, far], candidates: 2, line: 9)], _none), "the first sync");
            var mixed = Ok(await build.SyncEdges(EdgeBasis.Syntax, [.. Ambiguous(caller, [near, far], candidates: 3), .. Ambiguous(caller, [far, near], candidates: 3, line: 9)], _none), "a new count, and a new order at line 9");

            Expect.That(mixed == new EdgeSync(2, 2, 2), "the site with a new order is written again, the other one is updated");
            Succeeds(await build.Publish(Meta(), _none), "publishing");
        }

        var reader = await Reader(store);
        await using (reader)
        {
            var walk = Ok(await reader.Walk(caller.Ref, CallDirection.Callees, CallDepth.One, includeImplementations: false, _none), "walking");
            Expect.That(walk.Edges.Count == 4 && walk.Edges.All(static e => e.Candidates == 3), "all four rows carry the new count");
            Expect.That(walk.Edges.Where(static e => e.Line == 3).Select(static e => e.Other?.Ref).SequenceEqual([near.Ref, far.Ref]), "the updated site keeps its order");
            Expect.That(walk.Edges.Where(static e => e.Line == 9).Select(static e => e.Other?.Ref).SequenceEqual([far.Ref, near.Ref]), "the rewritten site has the new order");
        }
    }

    // The rows of one ambiguous call site, in rank order.
    private static IEnumerable<EdgeRecord> Ambiguous(SymbolRecord from, SymbolRecord[] targets, int candidates, int line = 3)
        => targets.Select(to => CallEdge(from, to, line) with { Confidence = Confidence.Ambiguous, Candidates = candidates });
}
