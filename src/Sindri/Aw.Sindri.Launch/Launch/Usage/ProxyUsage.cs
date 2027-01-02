using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch.Usage;

/// <summary>
/// Only the current SSE line (or single JSON document) is buffered. Counts are cumulative snapshots, so a stream's counts are final only once it
/// reports a successful end: an error event can follow the first snapshot on a response that still ends cleanly with status 200.
/// </summary>
[SuppressMessage("Meziantou.Analyzer", "MA0182:Internal type is apparently never used", Justification = "Host Composition.RegisterProxy constructs the reader via InternalsVisibleTo for each response.")]
internal sealed class ProxyUsage(bool events) : IProxyUsage
{
    private readonly ArrayBufferWriter<byte> _pending = new();
    private string? _model;
    private long _input;
    private long _output;
    private long _read;
    private long _write;
    private bool _seenInput;
    private bool _seenOutput;
    private bool _ended;

    public void Feed(ReadOnlySpan<byte> bytes)
    {
        while (events && bytes.IndexOf((byte)'\n') is var end && end >= 0)
        {
            _pending.Write(bytes[..end]);
            Consume();
            bytes = bytes[(end + 1)..];
        }

        _pending.Write(bytes);
    }

    public ModelTokens? Finish()
    {
        Consume();
        return (_ended || !events) && _seenInput && _seenOutput && _model is not null ? new ModelTokens(_model, _input, _read, _write, _output) : null;
    }

    private void Consume()
    {
        var line = _pending.WrittenMemory;
        if (!events || line.Span.StartsWith("data:"u8))
        {
            using var document = UsageJson.Parse(events ? line[5..] : line);   // reads the buffer in place, so the buffer is cleared after it
            if (document is not null)
            {
                Read(document.RootElement);
            }
        }

        _pending.ResetWrittenCount();
    }

    private void Read(JsonElement root)
    {
        _ended |= EndsStream(UsageJson.Text(root, "type"));
        var message = UsageJson.Object(root, "response") ?? UsageJson.Object(root, "message") ?? root;
        _model = UsageJson.Text(message, "model") ?? _model;
        if (UsageJson.Object(message, "usage") is { } usage)
        {
            Count(usage);
        }
    }

    private static bool EndsStream(string? type) =>
        string.Equals(type, "message_stop", StringComparison.Ordinal)
        || string.Equals(type, "response.completed", StringComparison.Ordinal)
        || string.Equals(type, "response.incomplete", StringComparison.Ordinal);

    private void Count(JsonElement usage)
    {
        _seenInput |= UsageJson.TryCount(usage, "input_tokens", out var input);
        _seenOutput |= UsageJson.TryCount(usage, "output_tokens", out var output);
        var cached = UsageJson.Object(usage, "input_tokens_details") is { } details ? UsageJson.Count(details, "cached_tokens") : 0;
        _input = Math.Max(_input, input - cached);
        _read = Math.Max(_read, Math.Max(cached, UsageJson.Count(usage, "cache_read_input_tokens")));
        _write = Math.Max(_write, UsageJson.Count(usage, "cache_creation_input_tokens"));
        _output = Math.Max(_output, output);
    }
}
