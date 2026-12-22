using System.Buffers;
using System.Text;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Infrastructure.Launch.Usage;

namespace Aw.Sindri.Host.Proxy;

/// <summary>Only the current SSE line (or single JSON document) is buffered. Counts are cumulative snapshots.</summary>
internal sealed class ProxyUsage(bool events)
{
    private readonly ArrayBufferWriter<byte> _pending = new();
    private string? _model;
    private long _input;
    private long _output;
    private long _read;
    private long _write;
    private bool _seen;

    internal void Feed(ReadOnlySpan<byte> bytes)
    {
        while (events && bytes.IndexOf((byte)'\n') is var end && end >= 0)
        {
            _pending.Write(bytes[..end]);
            Consume();
            bytes = bytes[(end + 1)..];
        }

        _pending.Write(bytes);
    }

    internal ModelTokens? Finish()
    {
        Consume();
        return _seen && _model is not null ? new ModelTokens(_model, _input, _read, _write, _output) : null;
    }

    private void Consume()
    {
        var line = Encoding.UTF8.GetString(_pending.WrittenSpan);
        _pending.Clear();
        if (events && !line.StartsWith("data:", StringComparison.Ordinal))
        {
            return;
        }

        using var document = UsageJson.Parse(events ? line[5..] : line);
        if (document is null)
        {
            return;
        }

        var root = document.RootElement;
        var message = UsageJson.Object(root, "response") ?? UsageJson.Object(root, "message") ?? root;
        _model = UsageJson.Text(message, "model") ?? _model;
        if (UsageJson.Object(message, "usage") is { } usage)
        {
            _seen = true;
            var cached = UsageJson.Object(usage, "input_tokens_details") is { } details ? UsageJson.Count(details, "cached_tokens") : 0;
            _input = Math.Max(_input, UsageJson.Count(usage, "input_tokens") - cached);
            _read = Math.Max(_read, Math.Max(cached, UsageJson.Count(usage, "cache_read_input_tokens")));
            _write = Math.Max(_write, UsageJson.Count(usage, "cache_creation_input_tokens"));
            _output = Math.Max(_output, UsageJson.Count(usage, "output_tokens"));
        }
    }
}
