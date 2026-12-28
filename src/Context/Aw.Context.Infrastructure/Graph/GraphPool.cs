using Aw.Context.Core.Graph;
using Aw.Context.Core.Sources;

namespace Aw.Context.Infrastructure.Graph;

/// <summary>
/// The strings and keys of one load. A map names each node key once per edge end and each record key once per citation, and the
/// loaded map is held (#5852): every row gets the one instance.
/// </summary>
internal sealed class GraphPool
{
    private readonly Dictionary<string, string> _texts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, NodeKey> _nodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RecordKey> _records = new(StringComparer.Ordinal);

    public string Text(string read)
    {
        if (_texts.TryGetValue(read, out var held))
        {
            return held;
        }

        _texts.Add(read, read);
        return read;
    }

    public NodeKey Node(string read)
    {
        if (!_nodes.TryGetValue(read, out var key))
        {
            key = NodeKey.From(read);
            _nodes.Add(read, key);
        }

        return key;
    }

    public RecordKey Record(string read)
    {
        if (!_records.TryGetValue(read, out var key))
        {
            key = RecordKey.From(read);
            _records.Add(read, key);
        }

        return key;
    }
}
