using System.Globalization;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Planning;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;

namespace Aw.CodeIndex.Core.Embedding;

/// <summary>
/// The embeddings layer (spec §5.6, §5.7). A build only <see cref="Record(IIndexBuild, EmbeddingsSettings, CancellationToken)"/>s where the layer stands from the counts; the embed slice
/// asks the model outside the heavy slot (<see cref="Probe"/>, <see cref="Make"/>) and then puts what it made into a build (<see cref="Write"/>).
/// </summary>
/// <param name="embedder">The embedding model.</param>
/// <param name="clock">The time source.</param>
public sealed class EmbeddingsLayer(IEmbedder embedder, TimeProvider clock)
{
    /// <summary>The structure stamp a build wants, with the settings' model on it (<see cref="StructureStamp.WithModel"/>).</summary>
    /// <param name="stamp">The parser's and settings' stamp.</param>
    /// <param name="settings">The embeddings settings.</param>
    /// <returns>The stamp.</returns>
    public string StampWithModel(string stamp, EmbeddingsSettings settings) => StructureStamp.WithModel(stamp, embedder.IdentityFor(settings));

    /// <summary>Whether only a build can make this model's vectors: the index was read for another one, and the texts of its embedded symbols are gone.</summary>
    /// <param name="layers">The index's layer rows.</param>
    /// <param name="settings">The embeddings settings.</param>
    /// <returns>False when the layer is off.</returns>
    public bool NeedsBuild(IReadOnlyList<LayerRecord> layers, EmbeddingsSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Enabled && StructureStamp.ReadForAnotherModel(layers, embedder.IdentityFor(settings));
    }

    /// <summary>Records the layer's row from the counts, without calling the model: ok when every symbol has a vector, pending while some have not (the embed slice finishes them), disabled when the profile turns embeddings off.</summary>
    /// <param name="build">The build file.</param>
    /// <param name="settings">The embeddings settings.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>How many symbols have a vector and how many should; an error only when the build file cannot be read or written.</returns>
    public async ValueTask<Result<EmbeddingProgress>> Record(IIndexBuild build, EmbeddingsSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Enabled
            ? await Settle(build, embedder.ModelFor(settings), failure: null, cancellationToken).ConfigureAwait(false)
            : await Disabled(build, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Asks whether the model can embed now; a layer the profile turned off asks nothing.</summary>
    /// <param name="settings">The embeddings settings.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What the model answered.</returns>
    public async ValueTask<Result<ModelAnswer>> Probe(EmbeddingsSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!settings.Enabled)
        {
            return ModelAnswer.Fine;
        }

        var probed = await embedder.Probe(settings, cancellationToken).ConfigureAwait(false);
        return probed.IsError ? new ModelAnswer(probed.Error) : ModelAnswer.Fine;
    }

    /// <summary>Makes the vectors of a page of symbols and keeps them in the stage, request by request; a text the stage has a vector for is not sent again.</summary>
    /// <param name="page">The symbols and where their vectors go.</param>
    /// <param name="cancellationToken">Cancels the call between requests.</param>
    /// <returns>What the model answered; an error only when the stage cannot be read or written.</returns>
    public async ValueTask<Result<ModelAnswer>> Make(EmbedPage page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        var model = embedder.IdentityFor(page.Settings);   // not the name: the same name with another digest makes other vectors
        var texts = page.Candidates.Select(EmbedText.Of).Select(static text => (Text: text, Hash: EmbedText.HashOf(text))).ToList();
        var staged = await page.Stage.Find(model, [.. texts.Select(static t => t.Hash)], cancellationToken).ConfigureAwait(false);
        if (staged.IsError)
        {
            return staged.Error;
        }

        var missing = texts.Where(t => !staged.Value.ContainsKey(t.Hash)).ToList();
        var done = page.Before.Embedded + texts.Count - missing.Count;
        foreach (var batch in missing.Chunk(CodeIndexRules.EmbedBatchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var vectors = await embedder.Embed(page.Settings, [.. batch.Select(static t => t.Text)], cancellationToken).ConfigureAwait(false);
            if (vectors.IsError)
            {
                return new ModelAnswer(vectors.Error);
            }

            // An empty vector marks a text the model refused even alone. It is kept as well, so the symbol gets a marker row and is no
            // candidate in the next run; the store counts it as refused, not as embedded.
            var kept = await page.Stage.Add([.. batch.Select((t, i) => new StagedVector(t.Hash, model, vectors.Value[i]))], cancellationToken).ConfigureAwait(false);
            if (kept.IsError)
            {
                return kept.Error;
            }

            done += batch.Length;
            page.Progress.Report(string.Create(CultureInfo.InvariantCulture, $"embeddings {done:N0} of {page.Before.Embeddable:N0}"));
        }

        return ModelAnswer.Fine;
    }

    /// <summary>Writes the staged vectors into a build file, each to the symbols whose text it was made from, and records the layer's row; a model that failed leaves the layer unavailable with the failure's code, never a failed build.</summary>
    /// <param name="build">The build file.</param>
    /// <param name="stage">The staged vectors.</param>
    /// <param name="settings">The embeddings settings.</param>
    /// <param name="answer">What the model answered.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>How many symbols have a vector and how many should; an error only when a file cannot be read or written.</returns>
    public async ValueTask<Result<EmbeddingProgress>> Write(IIndexBuild build, IVectorStage stage, EmbeddingsSettings settings, ModelAnswer answer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(answer);
        if (!settings.Enabled)
        {
            return await Disabled(build, cancellationToken).ConfigureAwait(false);
        }

        var model = embedder.ModelFor(settings);
        var written = await WriteStaged(build, stage, settings, cancellationToken).ConfigureAwait(false);
        if (written.IsError)
        {
            return written.Error;
        }

        // a run's result also says how many vectors it found already there (carried) and how many it wrote
        var settled = await Settle(build, model, answer.Failure, cancellationToken).ConfigureAwait(false);
        return settled.IsError ? settled : settled.Value with { Carried = settled.Value.Embedded - written.Value, Made = written.Value };
    }

    private async ValueTask<Result<int>> WriteStaged(IIndexBuild build, IVectorStage stage, EmbeddingsSettings settings, CancellationToken cancellationToken)
    {
        var model = embedder.ModelFor(settings);
        var written = 0;
        SymbolRef? after = null;
        while (true)
        {
            var candidates = await build.EmbedCandidates(after, CodeIndexRules.EmbedPageSize, cancellationToken).ConfigureAwait(false);
            if (candidates.IsError || candidates.Value.Count == 0)
            {
                return candidates.IsError ? candidates.Error : written;
            }

            var page = candidates.Value.Select(static c => (c.Symbol, Hash: EmbedText.HashOf(EmbedText.Of(c)))).ToList();
            var staged = await stage.Find(embedder.IdentityFor(settings), [.. page.Select(static c => c.Hash)], cancellationToken).ConfigureAwait(false);
            if (staged.IsError)
            {
                return staged.Error;
            }

            var records = page.Where(c => staged.Value.ContainsKey(c.Hash)).Select(c => new EmbeddingRecord(c.Symbol, model, staged.Value[c.Hash])).ToList();
            var stored = await build.WriteEmbeddings(records, cancellationToken).ConfigureAwait(false);
            if (stored.IsError)
            {
                return stored.Error;
            }

            written += records.Count(static r => r.Vector.Length > 0);
            after = page[^1].Symbol;
        }
    }

    // Records what the layer ended as: unavailable with the failure's code when the model failed (the vectors made so far stay),
    // otherwise ok when every symbol has a vector or was refused (the code is then 017) and pending when the cap left some for the next build.
    private async ValueTask<Result<EmbeddingProgress>> Settle(IIndexBuild build, string model, Error? failure, CancellationToken cancellationToken)
    {
        var counted = await build.CountEmbeddings(cancellationToken).ConfigureAwait(false);
        if (counted.IsError)
        {
            return counted.Error;
        }

        var (embedded, embeddable, refused) = (counted.Value.Embedded, counted.Value.Embeddable, counted.Value.Refused);

        // A refused symbol is settled: the layer is ok once every other symbol has a vector, and the code names the refusals (SND-CODEIDX-017).
        var state = failure is not null ? LayerState.Unavailable : embedded + refused >= embeddable ? LayerState.Ok : LayerState.Pending;
        var code = failure?.Code ?? (refused > 0 ? CodeIndexErrors.EmbeddingInputRejected.Code : null);
        var detail = string.Create(CultureInfo.InvariantCulture, $"{embedded} of {embeddable} embedded") + (refused > 0 ? string.Create(CultureInfo.InvariantCulture, $", {refused} refused") : string.Empty);
        var recorded = await Record(build, new LayerRecord(LayerName.Embeddings, model, state, code, detail, clock.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        return recorded.IsError ? recorded.Error : counted.Value;
    }

    private async ValueTask<Result<EmbeddingProgress>> Disabled(IIndexBuild build, CancellationToken cancellationToken)
    {
        var off = await Record(build, new LayerRecord(LayerName.Embeddings, "none", LayerState.Disabled, Code: null, "disabled by the profile", clock.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        return off.IsError ? off.Error : new EmbeddingProgress(0, 0);
    }

    private static async ValueTask<Result<Unit>> Record(IIndexBuild build, LayerRecord layer, CancellationToken cancellationToken)
        => await build.SetLayer(layer, cancellationToken).ConfigureAwait(false);
}
