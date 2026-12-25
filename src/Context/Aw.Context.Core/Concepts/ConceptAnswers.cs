using Aw.Context.Core.Engine;
using Aw.Context.Core.Map;
using Aw.Context.Core.Trust;
using Aw.Kernel;

namespace Aw.Context.Core.Concepts;

/// <summary>
/// The concepts and glossary answers, read from <see cref="IConceptAnswerStore"/> when one is kept under the read's key (issue 3676), else built from the map by
/// <see cref="ConceptBuilder"/> and <see cref="ConceptGlossaryBuilder"/> and kept. A concepts search ('q') is built every time: each typed text would be a row of its own.
/// The store is a cache: when it can't answer or can't keep, the read builds the answer as it did before.
/// </summary>
/// <param name="reader">Reads the map the caller may see.</param>
/// <param name="store">The kept answers.</param>
/// <param name="scrubbers">Builds the scrubbers whose rules digest is part of every key.</param>
public sealed class ConceptAnswers(ConceptReader reader, IConceptAnswerStore store, IScrubberFactory scrubbers)
{
    /// <summary>One page of the concepts of the map the caller may read, as kept: no row has a last change yet (the read lays it over with <see cref="KeptConcepts.With"/>).</summary>
    /// <param name="scope">The profile's context section and repos, and the caller.</param>
    /// <param name="query">Which map, whose repo, the filter and the page.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The kept answer, or the read's refusal.</returns>
    public async ValueTask<Result<KeptConcepts>> Concepts(ContextScope scope, ConceptsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(query);
        var basis = query.Q is null ? await Basis(scope, query.Read, cancellationToken).ConfigureAwait(false) : null;
        var key = basis is null || Ruleset(scope) is not { } rules ? null : ConceptAnswerKey.Concepts(basis, query, scope, rules);
        if (key is not null && await store.Concepts(key, cancellationToken).ConfigureAwait(false) is { IsSuccess: true, Value: { } kept })
        {
            return kept;
        }

        var read = await reader.Read(scope, query.Read, query.Repo, cancellationToken).ConfigureAwait(false);
        var built = read.IsError ? read.Error : Kept(read.Value, query);
        if (built.IsSuccess && basis is not null && key is not null)
        {
            _ = await store.Keep(key, basis, built.Value, cancellationToken).ConfigureAwait(false);   // a row not kept is built again next time
        }

        return built;
    }

    /// <summary>The glossary of the map the caller may read.</summary>
    /// <param name="scope">The profile's context section and repos, and the caller.</param>
    /// <param name="query">Which map and whose repo.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The view, or the read's refusal.</returns>
    public async ValueTask<Result<ConceptGlossaryView>> Glossary(ContextScope scope, ConceptGlossaryQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(query);
        var basis = await Basis(scope, query.Read, cancellationToken).ConfigureAwait(false);
        var key = basis is null || Ruleset(scope) is not { } rules ? null : ConceptAnswerKey.Glossary(basis, query, scope, rules);
        if (key is not null && await store.Glossary(key, cancellationToken).ConfigureAwait(false) is { IsSuccess: true, Value: { } kept })
        {
            return kept;
        }

        var read = await reader.Read(scope, query.Read, query.Repo, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        var built = ConceptGlossaryBuilder.Build(read.Value.Basis, read.Value.Graph, read.Value.Text, read.Value.Pins);
        if (basis is not null && key is not null)
        {
            _ = await store.Keep(key, basis, built, cancellationToken).ConfigureAwait(false);
        }

        return built;
    }

    /// <summary>
    /// Builds and keeps the answers the app reads, right after a map version became current: every page of the concepts, without links, and the
    /// glossary, for the owner in the app (a human over HTTP), of each repo when the profile has several and of the whole map. Each repo's map is loaded once and every answer
    /// of it is cut from that read. The whole map comes last, so that a store past its bound drops a single repo's rows first. It never fails the publish: a read that is refused or a store that can't keep leaves the read to build the answer itself.
    /// </summary>
    /// <param name="scope">The publisher's scope: the profile's context section and repos.</param>
    /// <param name="cancellationToken">Cancels the fill (the version stays published).</param>
    /// <returns>A task that completes when the fill ends.</returns>
    public async ValueTask Fill(ContextScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var app = scope with { Caller = new ContextCaller(ContextCallerKind.Human, Repo: null, ContextClient.Http) };
        IReadOnlyList<string?> repos = scope.Repos.Count > 1 ? [.. scope.Repos.Select(r => r.Name.Value), null] : [null];
        try
        {
            foreach (var repo in repos)
            {
                await FillRepo(app, repo, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // the version is published; the reads build what the fill didn't keep
        }
    }

    // One load of the repo's map, every page of its concepts and its glossary cut from it. A refused caller or a store with no such version keeps nothing.
    private async ValueTask FillRepo(ContextScope app, string? repo, CancellationToken cancellationToken)
    {
        var basis = await Basis(app, MapRead.Current, cancellationToken).ConfigureAwait(false);
        if (basis is null || Ruleset(app) is not { } rules)
        {
            return;
        }

        var read = await reader.Read(app, MapRead.Current, repo, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return;
        }

        var filling = new Filling(app, basis, rules, repo);
        await KeepPages(filling, read.Value, cancellationToken).ConfigureAwait(false);
        var key = ConceptAnswerKey.Glossary(basis, new ConceptGlossaryQuery(MapRead.Current, repo), app, rules);
        var glossary = ConceptGlossaryBuilder.Build(read.Value.Basis, read.Value.Graph, read.Value.Text, read.Value.Pins);
        _ = await store.Keep(key, basis, glossary, cancellationToken).ConfigureAwait(false);
    }

    // Page after page until the last one; a page not kept is built again by its first read.
    private async ValueTask KeepPages(Filling filling, ConceptRead read, CancellationToken cancellationToken)
    {
        string? cursor = null;
        do
        {
            var query = new ConceptsQuery(MapRead.Current, new ConceptPage(cursor), filling.Repo) { Links = false };
            var page = Kept(read, query);
            if (page.IsError)
            {
                return;
            }

            var key = ConceptAnswerKey.Concepts(filling.Basis, query, filling.Scope, filling.Ruleset);
            _ = await store.Keep(key, filling.Basis, page.Value, cancellationToken).ConfigureAwait(false);
            cursor = page.Value.View.Next;
        }
        while (cursor is not null);
    }

    // The map-derived answer with the map's repos and its rows' code paths; the read's basis carries no change times, so no kept row holds one.
    private static Result<KeptConcepts> Kept(ConceptRead read, ConceptsQuery query)
    {
        var view = ConceptBuilder.Build(read.Basis, query, read.Graph, read.Text, read.Pins);
        return view.IsError ? view.Error : new KeptConcepts(view.Value with { Repos = read.Repos }, ConceptBuilder.CodePathsOf(view.Value.Concepts.Select(c => c.Id), read.Graph));
    }

    // The digest of the rules this read scrubs with, or null when the profile's patterns don't build (the read then refuses, and nothing is kept).
    private string? Ruleset(ContextScope scope)
    {
        var built = SettingsReader.Read(scope.Settings).Bind(s => scrubbers.For(s.ExtraPatterns));
        return built.IsSuccess ? built.Value.Ruleset.Value : null;
    }

    // The stored map the read names, when the caller may read it at all: a refused caller is refused by the read, never answered from a kept row.
    private async ValueTask<ConceptAnswerBasis?> Basis(ContextScope scope, MapRead read, CancellationToken cancellationToken) =>
        MapAccess.Gate(scope) is null && await store.Basis(read, cancellationToken).ConfigureAwait(false) is { IsSuccess: true, Value: { } basis } ? basis : null;

    // What every key of one repo's fill starts from.
    private readonly record struct Filling(ContextScope Scope, ConceptAnswerBasis Basis, string Ruleset, string? Repo);
}
