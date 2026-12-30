using Aw.Redaction;
using Aw.Sindri.Core.Workshop.Proxy;

namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal sealed class TrafficRingBuffer(int capacity, IRedactor redactor)
{
    private readonly Lock _gate = new();
    private readonly WorkshopTrafficEntry[] _items = new WorkshopTrafficEntry[capacity >= 1 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity), "Traffic capacity must be at least 1")];
    private readonly IRedactor _redactor = redactor ?? throw new ArgumentNullException(nameof(redactor));
    private int _head;
    private int _count;
    private long _nextId;

    internal void Record(TrafficSample sample)
    {
        var method = _redactor.Scrub(sample.Method).Text;
        var path = _redactor.Scrub(ScrubSecretQueryParams(sample.Path)).Text;
        var traceparent = sample.Traceparent is null ? null : _redactor.Scrub(sample.Traceparent).Text;

        lock (_gate)
        {
            var id = ++_nextId;
            var entry = new WorkshopTrafficEntry(id, method, path, sample.Status, sample.DurationMs, traceparent, sample.TimestampUtc, sample.Uncovered);
            if (_count < _items.Length)
            {
                _items[(_head + _count) % _items.Length] = entry;
                _count++;
            }
            else
            {
                _items[_head] = entry;
                _head = (_head + 1) % _items.Length;
            }
        }
    }

    internal IReadOnlyList<WorkshopTrafficEntry> Snapshot()
    {
        lock (_gate)
        {
            var result = new WorkshopTrafficEntry[_count];
            for (var i = 0; i < _count; i++)
            {
                result[i] = _items[(_head + i) % _items.Length];
            }

            return result;
        }
    }

    private string ScrubSecretQueryParams(string path)
    {
        var q = path.IndexOf('?', StringComparison.Ordinal);
        if (q < 0 || q == path.Length - 1)
        {
            return path;
        }

        var prefix = path[..q];
        var pairs = path[(q + 1)..].Split('&');
        for (var i = 0; i < pairs.Length; i++)
        {
            var eq = pairs[i].IndexOf('=', StringComparison.Ordinal);
            if (eq > 0)
            {
                var rawKey = pairs[i][..eq];
                var decodedKey = TryUnescape(rawKey);
                if (_redactor.IsSecretName(rawKey) || _redactor.IsSecretName(decodedKey))
                {
                    pairs[i] = rawKey + "=[REDACTED:secret-name]";
                }
            }
        }

        return prefix + "?" + string.Join('&', pairs);
    }

    private static string TryUnescape(string value)
    {
        try
        {
            return Uri.UnescapeDataString(value);
        }
        catch (UriFormatException)
        {
            return value;
        }
    }
}
