using Aw.Context.Core.Code;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Extract;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Lenses;
using Aw.Context.Core.LensSupport;
using Aw.Context.Core.Map;
using Aw.Context.Core.Records;
using Aw.Context.Core.Symbols;
using Aw.Context.Core.Trust;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Context.Features.GetLenses;

/// <summary>
/// The intent, product and code bands around one node (spec §8.9): the map the caller may read (a session's graph is already cut
/// to its repo) as of the current version, the draft or a retained version, the anchor resolved like any node name, the view built by
/// <see cref="LensesBuilder"/> to the profile's cascade depth, and every label cleaned like every answer's. Only text a model wrote and nobody confirmed is fenced; file names are not.
/// </summary>
internal sealed class GetLensesService(MapReader reader, LensBasisReader bases, IScrubberFactory scrubbers, ICodeSymbolSource symbols, IRepoReader repoReader, IRecordStore records, TimeProvider clock) : IService<GetLensesRequest, LensesView>
{
    public async ValueTask<Result<LensesView>> Handle(GetLensesRequest request, CancellationToken cancellationToken)
    {
        var settings = SettingsReader.Read(request.Scope.Settings);
        var built = settings.Bind(s => scrubbers.For(s.ExtraPatterns));
        if (built.IsError)
        {
            return built.Error;
        }

        var depth = request.Depth ?? settings.Value.CascadeDepth;
        if (QueryRules.CheckDepth(depth) is { } badDepth)
        {
            return badDepth;
        }

        var hops = QueryRules.ParseHops(request.Hops);
        if (hops.IsError)
        {
            return hops.Error;
        }

        var read = await reader.ReadViewAt(request.Scope, request.Read, cancellationToken).ConfigureAwait(false);
        var anchor = read.IsError ? read.Error : AnchorMatch.Resolve(read.Value.Graph, request.Anchor, new MapText(built.Value).Anchors, request.Scope.Repos);
        if (read.IsError || anchor.IsError)
        {
            return read.IsError ? read.Error : anchor.Error;
        }

        var basis = (await bases.For(new BasisAsk(read.Value, settings.Value, request.Scope, request.Read.Draft, new MapText(built.Value).Anchors), cancellationToken).ConfigureAwait(false)) with { Cascade = QueryRules.CascadeFor(hops.Value, settings.Value) };
        var lenses = LensesBuilder.Build(basis, read.Value.Graph, anchor.Value.Key, depth, read.Value.Conflicts);
        var view = await Enrich(lenses, settings.Value, (request.Scope, read.Value.Snapshot.Version, built.Value.Egress), cancellationToken).ConfigureAwait(false);
        return view.Map(v => LensTexts.Clean(DemotedFiles.Last(v, request.Scope.Repos), new MapText(built.Value, FencePolicies.For(request.Scope.Caller))));
    }

    private async Task<Result<LensesView>> Enrich(Result<LensesView> lenses, ContextSettings settings, (ContextScope Scope, MapVersion Version, IEgressScrubber Egress) at, CancellationToken cancellationToken)
    {
        if (lenses.IsError)
        {
            return lenses;
        }

        var view = await WithSymbols(lenses.Value, settings, at.Scope, at.Version, cancellationToken).ConfigureAwait(false);
        return view.IsError ? view : await Cited(view.Value, settings, at.Egress, cancellationToken).ConfigureAwait(false);
    }

    // #1702: the intent records' citations, from the record store; a record it can't give stays uncited.
    private async Task<Result<LensesView>> Cited(LensesView view, ContextSettings settings, IEgressScrubber egress, CancellationToken cancellationToken)
    {
        var reading = new LensCitations.Reading(records, settings.LinearTeams.ToHashSet(StringComparer.Ordinal), egress, clock.GetUtcNow());
        var (intent, cites) = await LensCitations.Cite(view.Bands.Intent, reading, cancellationToken).ConfigureAwait(false);
        return view with { Bands = view.Bands with { Intent = intent }, Cites = cites };
    }

    private const string SymbolLevel = "symbol";

    // Phase 9, #3776: the code band's symbols, read once per repo the band's files are in (a file row names its repo) and joined by RepoSymbols. A file that names no repo is read in the scope's only repo, else not at all.
    // The links come from the files' file-level 'implements'.
    private async Task<Result<LensesView>> WithSymbols(LensesView view, ContextSettings settings, ContextScope scope, MapVersion version, CancellationToken cancellationToken)
    {
        var repos = ScopeRules.Resolve(settings, scope.Repos, scope.Caller, scope.LeftOut);
        var code = view.Bands.Code;
        if (repos.IsError || repos.Value.Count == 0 || code.Files.Count == 0)
        {
            return view;
        }

        var columns = new List<LensSymbols>();
        foreach (var repo in repos.Value)
        {
            var files = code.Files.Where(f => f.Repo is null ? repos.Value.Count == 1 : string.Equals(f.Repo, repo.Name.Value, StringComparison.Ordinal)).ToList();
            if (files.Count == 0)
            {
                continue;
            }

            var links = files.Where(f => f.Implements.Count > 0).Select(f => (f.Path, f.Implements)).ToList();
            var read = await SymbolColumn.Read(new TrailingCodeSymbolSource(symbols, repoReader, repo), new SymbolColumnReading(repo, version, [.. files.Select(f => f.Path)], links), cancellationToken).ConfigureAwait(false);
            columns.Add(repos.Value.Count > 1 ? read with { Repos = [repo.Name.Value] } : read);   // #3861: with several repos the band can say which one has no index
        }

        if (columns.Count == 0)
        {
            return view with { Bands = view.Bands with { Code = code with { Symbols = LensSymbols.Unavailable with { Reason = "files are in no single repo" } } } };
        }

        var column = RepoSymbols.Join(columns);
        var answered = columns.Exists(c => c.State != SymbolsState.Unavailable);   // an index that answers (ok, or stale with both commits named) makes the code coverage symbol-level
        var coverage = answered ? view.Coverage with { Code = view.Coverage.Code with { Level = SymbolLevel } } : view.Coverage;
        return view with { Bands = view.Bands with { Code = code with { Symbols = column } }, Coverage = coverage };
    }
}
