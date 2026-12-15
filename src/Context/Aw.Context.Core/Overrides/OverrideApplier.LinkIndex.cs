using Aw.Context.Core.Graph;

namespace Aw.Context.Core.Overrides;

public static partial class OverrideApplier
{
    private sealed partial class Working
    {
        // A decision can only look up a link it names. Leave unrelated edges out of the index, including after a move.
        private void IndexLink(Dictionary<string, List<int>> index, GraphEdge edge, int slot)
        {
            if (_wantedLinks.TryGetValue(LinkIds.For(edge).Value, out var link))
            {
                At(index, link).Add(slot);
            }
        }

        private Dictionary<string, List<int>> EdgesByLink()
        {
            if (_edgesByLink is null)
            {
                _edgesByLink = new(StringComparer.Ordinal);
                for (var i = 0; i < _edges.Count; i++)
                {
                    if (_edges[i] is { } edge)
                    {
                        IndexLink(_edgesByLink, edge, i);
                    }
                }
            }

            return _edgesByLink;
        }
    }
}
