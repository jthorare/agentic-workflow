using System.Collections;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>What a fake was asked, in order. Calls made side by side write it from several threads, and a test that reads it gets what was there at that moment.</summary>
internal sealed class CallLog : IReadOnlyList<string>
{
    private readonly Lock _gate = new();
    private readonly List<string> _lines = [];

    /// <inheritdoc />
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _lines.Count;
            }
        }
    }

    /// <inheritdoc />
    public string this[int index]
    {
        get
        {
            lock (_gate)
            {
                return _lines[index];
            }
        }
    }

    /// <inheritdoc />
    public IEnumerator<string> GetEnumerator()
    {
        lock (_gate)
        {
            return ((IEnumerable<string>)[.. _lines]).GetEnumerator();
        }
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    internal bool Contains(string line) => this.Contains(line, StringComparer.Ordinal);

    internal void Add(string line)
    {
        lock (_gate)
        {
            _lines.Add(line);
        }
    }

    internal void Clear()
    {
        lock (_gate)
        {
            _lines.Clear();
        }
    }
}
