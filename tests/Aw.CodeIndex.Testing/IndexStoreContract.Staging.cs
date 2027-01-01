using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Model;
using Xunit;

namespace Aw.CodeIndex.Testing;

public abstract partial class IndexStoreContract
{
    /// <summary>Staged vectors are found by model and text hash, a refused text as an empty vector, and only the asked ones.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Staged_vectors_are_found_by_model_and_text()
    {
        var stage = Ok(await Create().OpenVectorStage(Repo, _none), "opening the stage");
        await using (stage)
        {
            Succeeds(await stage.Add([new StagedVector("a", "m", new float[] { 1, 0 }), new StagedVector("b", "m", ReadOnlyMemory<float>.Empty), new StagedVector("c", "other", new float[] { 0, 1 })], _none), "staging");

            var found = Ok(await stage.Find("m", ["a", "a", "b", "c", "d"], _none), "finding");

            Expect.That(found.Keys.Order(StringComparer.Ordinal).SequenceEqual(["a", "b"], StringComparer.Ordinal), "this model's vectors of the asked texts");
            Expect.That(found["a"].Span.SequenceEqual([1f, 0f]) && found["b"].Length == 0, "the vectors come back unchanged");
        }
    }

    /// <summary>What a stage kept is there when the repo's stage is opened again, until it is cleared.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task Staged_vectors_stay_until_they_are_cleared()
    {
        var store = Create();
        await using (var first = Ok(await store.OpenVectorStage(Repo, _none), "opening the stage"))
        {
            Succeeds(await first.Add([new StagedVector("a", "m", new float[] { 1, 0 })], _none), "staging");
        }

        await using (var second = Ok(await store.OpenVectorStage(Repo, _none), "opening it again"))
        {
            Expect.That(Ok(await second.Find("m", ["a"], _none), "finding").Count == 1, "a later run finds them");
            Succeeds(await second.Clear(_none), "clearing");
        }

        await using var third = Ok(await store.OpenVectorStage(Repo, _none), "opening it a third time");
        Expect.That(Ok(await third.Find("m", ["a"], _none), "finding").Count == 0, "nothing is left after a clear");
    }

    /// <summary>One run has a repo's stage at a time; another is told so at once.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_second_run_is_refused_the_stage_until_the_first_ends()
    {
        var store = Create();
        await using (Ok(await store.OpenVectorStage(Repo, _none), "opening the stage"))
        {
            var refused = await store.OpenVectorStage(Repo, _none);
            Expect.That(refused.IsError && refused.Error.Code == CodeIndexErrors.IndexBusy.Code, "SND-CODEIDX-016 while another run has it");
        }

        await using var later = Ok(await store.OpenVectorStage(Repo, _none), "opening it after the first ended");
    }

    /// <summary>The live index and a build file give the same symbols to embed, page by page in ref order, and the same counts.</summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task The_symbols_to_embed_are_read_in_pages_from_the_live_index_and_from_a_build()
    {
        var store = Create();
        SymbolRecord[] symbols = [WithText("A.One"), WithText("A.Three"), WithText("A.Two")];
        var build = await Begin(store, incremental: false);
        await using (build)
        {
            Succeeds(await build.WriteFiles([FileOf("src/A.cs", symbols)], _none), "writing");
            Expect.That(Ok(await build.EmbedCandidates(symbols[0].Ref, 1, _none), "the build's page").Single().Symbol == symbols[1].Ref, "the page after a symbol starts at the next one");
            Succeeds(await build.Publish(Meta(), _none), "publishing");
        }

        var reader = await Reader(store);
        await using (reader)
        {
            Expect.That(Ok(await reader.EmbedCandidates(after: null, 2, _none), "first page").Select(c => c.Symbol).SequenceEqual([symbols[0].Ref, symbols[1].Ref]), "at most the limit, in ref order");
            Expect.That(Ok(await reader.EmbedCandidates(symbols[1].Ref, 2, _none), "second page").Single() == new EmbedCandidate(symbols[2].Ref, "Two", symbols[2].Signature, "text of A.Two"), "the rest, with its text");
            Expect.That(Ok(await reader.CountEmbeddings(_none), "counts") == new EmbeddingProgress(0, 3), "what is embedded and what should be");
        }
    }

    private static SymbolRecord WithText(string qualified) => SymbolOf("src/A.cs", qualified) with { Body = "text of " + qualified };
}
