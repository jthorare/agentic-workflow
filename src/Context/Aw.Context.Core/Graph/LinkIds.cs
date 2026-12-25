using System.Buffers;
using System.Globalization;

namespace Aw.Context.Core.Graph;

/// <summary>Gives an edge its <see cref="LinkId"/>.</summary>
public static class LinkIds
{
    /// <summary>The id of <paramref name="edge"/>: 'edge:' and the first 16 hex digits of the SHA-256 of 'from', 'to' and the type's name, one per line.</summary>
    /// <param name="edge">The edge.</param>
    /// <returns>Its id; the same fact always gets the same one.</returns>
    public static LinkId For(GraphEdge edge)
    {
        ArgumentNullException.ThrowIfNull(edge);
        var type = edge.Type.ToString();
        var (from, to) = (edge.From.Value, edge.To.Value);
        var text = ArrayPool<char>.Shared.Rent(from.Length + to.Length + type.Length + 2);
        try
        {
            _ = text.AsSpan().TryWrite(CultureInfo.InvariantCulture, $"{from}\n{to}\n", out var written);
            var named = type.AsSpan().ToLowerInvariant(text.AsSpan(written));
            return LinkId.From(ContentId.Of("edge:", text.AsSpan(0, written + named)));
        }
        finally
        {
            ArrayPool<char>.Shared.Return(text);
        }
    }
}
