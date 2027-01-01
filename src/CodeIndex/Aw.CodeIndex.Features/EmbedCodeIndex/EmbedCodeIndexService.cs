using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Embedding;
using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Values;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.CodeIndex.Features.EmbedCodeIndex;

/// <summary>
/// The embed slice (spec §5.6, §5.7): embeds a repo's symbols that have no vector, without the heavy slot, and carries the work on
/// until the layer is ok (or the model fails, or the call is cancelled). It reads the symbols from the live index and keeps their vectors in the repo's
/// <see cref="IVectorStage"/>, so a batch copies nothing and a stop loses at most one request to the model (issue 6335). Only then does it copy the live index, write the
/// vectors into the copy and publish it: once per run, and once per <see cref="CodeIndexRules.EmbedPublishInterval"/> in a long one. It holds the repo's index lock only for that,
/// so a build of the same repo can come in at any time; the vectors belong to texts, not to rows, so the ones whose text is still there go into whatever index is live then.
/// </summary>
/// <param name="store">The index files.</param>
/// <param name="layer">The embeddings layer, which asks the model and writes the vectors.</param>
/// <param name="clock">The time source.</param>
public sealed class EmbedCodeIndexService(IIndexStore store, EmbeddingsLayer layer, TimeProvider clock) : IService<EmbedCodeIndexRequest, EmbedCodeIndexResponse>
{
    /// <inheritdoc />
    public async ValueTask<Result<EmbedCodeIndexResponse>> Handle(EmbedCodeIndexRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var opened = await store.OpenVectorStage(request.Repo.Name, cancellationToken).ConfigureAwait(false);
        if (opened.IsError)
        {
            return opened.Error;
        }

        await using (opened.Value.ConfigureAwait(false))
        {
            return await Run(request, opened.Value, cancellationToken).ConfigureAwait(false);
        }
    }

    private async ValueTask<Result<EmbedCodeIndexResponse>> Run(EmbedCodeIndexRequest request, IVectorStage stage, CancellationToken cancellationToken)
    {
        var last = -1;
        int? carried = null;
        var made = 0;
        while (true)
        {
            var answer = await Make(request, stage, cancellationToken).ConfigureAwait(false);
            if (answer.IsError)
            {
                return answer.Error;
            }

            var published = await Publish(request, stage, answer.Value, cancellationToken).ConfigureAwait(false);
            if (published.IsError)
            {
                return published;
            }

            // the first publish's carried count is what the run began with; later ones count the vectors of the ones before as carried
            carried ??= published.Value.Carried;
            made += published.Value.Made;
            var total = published.Value with { Carried = carried.Value, Made = made };
            if (total.Embeddings != LayerState.Pending || total.Embedded <= last)
            {
                return total;
            }

            last = total.Embedded;
        }
    }

    // Makes the vectors of the pending symbols, page by page, until none is left, the model fails or it is time to publish.
    private async ValueTask<Result<ModelAnswer>> Make(EmbedCodeIndexRequest request, IVectorStage stage, CancellationToken cancellationToken)
    {
        var started = clock.GetTimestamp();
        var counted = await Count(request.Repo, cancellationToken).ConfigureAwait(false);
        var answer = counted.IsError ? counted.Error : await layer.Probe(request.Repo.Settings.Embeddings, cancellationToken).ConfigureAwait(false);
        if (answer.IsError || answer.Value.Failure is not null || !request.Repo.Settings.Embeddings.Enabled)
        {
            return answer;
        }

        var before = counted.Value;
        SymbolRef? after = null;
        do
        {
            var candidates = await ReadPage(request.Repo.Name, after, cancellationToken).ConfigureAwait(false);
            if (candidates.IsError)
            {
                return candidates.Error;
            }

            if (candidates.Value.Count == 0)
            {
                return ModelAnswer.Fine;
            }

            answer = await layer.Make(new EmbedPage(request.Repo.Settings.Embeddings, stage, candidates.Value, before, request.Progress), cancellationToken).ConfigureAwait(false);
            after = candidates.Value[^1].Symbol;
            before = before with { Embedded = before.Embedded + candidates.Value.Count };
        }
        while (answer is { IsSuccess: true, Value.Failure: null } && clock.GetElapsedTime(started) < CodeIndexRules.EmbedPublishInterval);

        return answer;
    }

    private async ValueTask<Result<EmbeddingProgress>> Count(CodeIndexRepo repo, CancellationToken cancellationToken)
    {
        var live = await OpenLive(repo.Name, cancellationToken).ConfigureAwait(false);
        if (live.IsError)
        {
            return live.Error;
        }

        await using (live.Value.ConfigureAwait(false))
        {
            return layer.NeedsBuild(live.Value.Header.Layers, repo.Settings.Embeddings)
                ? OtherModel(repo.Name)
                : OrNotBuilt(repo.Name, await live.Value.CountEmbeddings(cancellationToken).ConfigureAwait(false));
        }
    }

    // Opened again for each page: a build may have published since, and the file it replaced can go.
    private async ValueTask<Result<IReadOnlyList<EmbedCandidate>>> ReadPage(RepoName repo, SymbolRef? after, CancellationToken cancellationToken)
    {
        var live = await OpenLive(repo, cancellationToken).ConfigureAwait(false);
        if (live.IsError)
        {
            return live.Error;
        }

        await using (live.Value.ConfigureAwait(false))
        {
            return OrNotBuilt(repo, await live.Value.EmbedCandidates(after, CodeIndexRules.EmbedPageSize, cancellationToken).ConfigureAwait(false));
        }
    }

    private async ValueTask<Result<IIndexReader>> OpenLive(RepoName repo, CancellationToken cancellationToken)
        => OrNotBuilt(repo, await store.OpenRead(repo, cancellationToken).ConfigureAwait(false));

    // A damaged index is one to build again, as a missing one is, wherever the read meets the damage: the embed run waits for that build.
    private static Result<T> OrNotBuilt<T>(RepoName repo, Result<T> read)
        => read.IsError && string.Equals(read.Error.Code, CodeIndexErrors.IndexDamaged.Code, StringComparison.Ordinal) ? NotBuilt(repo) : read;

    private async ValueTask<Result<EmbedCodeIndexResponse>> Publish(EmbedCodeIndexRequest request, IVectorStage stage, ModelAnswer answer, CancellationToken cancellationToken)
    {
        var repo = request.Repo;
        var begun = await store.BeginBuild(repo.Name, incremental: true, cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return begun.Error;
        }

        await using (begun.Value.ConfigureAwait(false))
        {
            if (begun.Value.Previous is not { } previous)
            {
                return NotBuilt(repo.Name);
            }

            // asked again here: a build for another model may have come in since the run began
            if (layer.NeedsBuild(previous.Layers, repo.Settings.Embeddings))
            {
                return OtherModel(repo.Name);
            }

            var written = await layer.Write(begun.Value, stage, repo.Settings.Embeddings, answer, cancellationToken).ConfigureAwait(false);
            if (written.IsError)
            {
                return written.Error;
            }

            var published = await begun.Value.Publish(previous.Meta with { BuiltAt = clock.GetUtcNow() }, cancellationToken).ConfigureAwait(false);
            if (published.IsError)
            {
                return published.Error;
            }

            // Vectors that stay after a failed clear do no harm: they are still right for their text, and the next run's publish clears them.
            _ = await stage.Clear(cancellationToken).ConfigureAwait(false);

            // the copy this publish replaced is no longer named by the pointer; drop it unless a reader holds it (#3128, #6149)
            _ = await store.Sweep(repo.Name, cancellationToken).ConfigureAwait(false);
            return new EmbedCodeIndexResponse(repo.Name, written.Value.Embedded, written.Value.Embeddable, written.Value.Carried, written.Value.Made, published.Value.Layers.First(l => l.Layer == LayerName.Embeddings).State);
        }
    }

    private static Error OtherModel(RepoName repo)
        => CodeIndexErrors.PinMismatch.With($"'{repo.Value}' was indexed for another embedding model than the profile names; build the index first.");

    private static Error NotBuilt(RepoName repo) => CodeIndexErrors.IndexNotBuilt.With($"There is no index for '{repo.Value}' to embed yet.");
}
