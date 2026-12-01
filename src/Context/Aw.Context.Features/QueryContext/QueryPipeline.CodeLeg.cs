using Aw.Context.Core.Engine;
using Aw.Context.Core.Graph;
using Aw.Context.Core.Map;
using Aw.Context.Core.Packing;
using Aw.Context.Core.Results;

namespace Aw.Context.Features.QueryContext;

internal sealed partial class QueryPipeline
{
    /// <summary>
    /// Adds the code leg's files to the 'code' section, after the graph's own (#3215): only for a text question, never under a pin (the index can't be cut to one), never for a backtest arm, and only
    /// when the host has a code index. A file the graph already lists is not listed twice. Every path and reason is scrubbed as the graph's code is.
    /// </summary>
    private async ValueTask<GraphPart> WithCodeLeg(GraphPart graph, (QueryContextRequest Request, PipelineInputs Inputs) asked, (ContextSettings Settings, IReadOnlyList<ContextRepo> Repos, IReadOnlyList<string> Terms) scope,
        MapText text, CancellationToken cancellationToken)
    {
        var (request, inputs) = asked;
        if (inputs.Code is not { } index || inputs.AsOf is not null || request.Query.Text is null || graph.Pins.Scope is not null)
        {
            return graph;
        }

        var budget = scope.Settings.CodeDeadline < scope.Settings.Deadline ? scope.Settings.CodeDeadline : scope.Settings.Deadline;
        var files = await new CodeLeg(index, clock).Find(scope.Terms, scope.Repos, budget, cancellationToken).ConfigureAwait(false);
        var listed = graph.Candidates.Select(c => c.Item.Node).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var marker = graph.Cites.ContainsKey(GraphAnswer.MapMarker) ? GraphAnswer.MapMarker : string.Empty;
        var added = files.Where(f => !listed.Contains("code:" + f.Path)).Take(CodeLeg.MaxFiles).Select(f => Candidate(f, text, marker)).ToList();
        return added.Count == 0 ? graph : graph with { Candidates = [.. graph.Candidates, .. added] };
    }

    private static PackCandidate Candidate(CodeLegFile file, MapText text, string marker)
    {
        var trust = TrustPolicy.For(Provenance.Deterministic, accepted: false);
        var item = new ResultItem("code", "code:" + file.Path, text.Line(file.Path), text.Line(file.Why), Score: null, [text.Line(file.Why)], Provenance.Deterministic, Confirmed: false, trust, Cites: []);
        return new PackCandidate("code", item with { Tokens = TokenEstimate.Of(item.Title) + TokenEstimate.Of(item.Text) }, marker);
    }
}
