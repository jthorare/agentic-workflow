using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Ops;

/// <summary>The 'set_meta' op: the workflow's own fields.</summary>
internal sealed partial class GraphEditSession
{
    private string? Meta(SetMetaOp meta)
    {
        if (meta.Name is { } name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return "the name can't be empty";
            }

            _name = name;
        }

        if (meta.Description is { } description)
        {
            _description = description.Length == 0 ? null : description;
        }

        if (meta.Concurrency is { } concurrency)
        {
            _concurrency = concurrency.Length == 0 ? null : concurrency;
        }

        if (meta.MaxRuns is { } maxRuns)
        {
            _maxRuns = maxRuns == 0 ? null : maxRuns;
        }

        return ResultOf(meta.Result);
    }

    private string? ResultOf(string? result)
    {
        if (result is null)
        {
            return null;
        }

        NodeId? named = null;
        if (result.Length > 0)
        {
            if (!NodeId.TryFrom(result, out var id))
            {
                return $"'{result}' is not a node id";
            }

            named = id;
        }

        // why: a name that matches no node is the validator's GRAPH-RESULT-001, which the batch reports like any finding
        _result = named;
        return null;
    }
}
