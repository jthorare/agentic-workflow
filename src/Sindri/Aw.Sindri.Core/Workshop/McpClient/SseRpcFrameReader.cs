using System.Text;
using System.Text.Json;

namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Incremental bounded SSE and JSON-RPC response reader that stops as soon as the expected JSON-RPC reply arrives.</summary>
/// <param name="expectedRpcId">Expected numeric JSON-RPC request identifier.</param>
/// <param name="maxBytes">Maximum response bytes buffered before stopping.</param>
public sealed class SseRpcFrameReader(long expectedRpcId, int maxBytes = SseRpcFrameReader.DefaultMaxBytes)
{
    /// <summary>Default maximum buffered response size (1 MiB).</summary>
    public const int DefaultMaxBytes = 1_048_576;

    private readonly StringBuilder _buffer = new();
    private readonly Decoder _utf8 = Encoding.UTF8.GetDecoder();
    private int _totalBytes;
    private string? _matched;

    /// <summary>Feeds one streamed chunk. Returns <see langword="false"/> to stop reading once the matching reply arrives or the byte limit is reached.</summary>
    /// <param name="chunk">UTF-8 response bytes.</param>
    /// <returns>True to continue reading, false to stop.</returns>
    public bool Feed(ReadOnlySpan<byte> chunk)
    {
        if (_matched is not null)
        {
            return false;
        }

        _totalBytes += chunk.Length;
        if (_totalBytes > maxBytes)
        {
            return false;
        }

        AppendUtf8(chunk, flush: false);
        if (DrainSseBlocks())
        {
            return false;
        }

        var trimmed = _buffer.ToString().Trim();
        if (trimmed.StartsWith('{') && trimmed.EndsWith('}') && MatchesReply(trimmed, expectedRpcId))
        {
            _matched = trimmed;
            return false;
        }

        return true;
    }

    /// <summary>Returns the matched JSON-RPC payload, or attempts a final parse of remaining buffered SSE data.</summary>
    /// <returns>The JSON-RPC payload string, or empty string if none matched.</returns>
    public string Finish()
    {
        if (_matched is not null)
        {
            return _matched;
        }

        AppendUtf8([], flush: true);
        var remaining = _buffer.ToString();
        var sse = ExtractSseData(remaining);
        if (sse.Length > 0 && MatchesReply(sse, expectedRpcId))
        {
            return sse;
        }

        var trimmed = remaining.Trim();
        return MatchesReply(trimmed, expectedRpcId) ? trimmed : string.Empty;
    }

    private void AppendUtf8(ReadOnlySpan<byte> bytes, bool flush)
    {
        var charCount = _utf8.GetCharCount(bytes, flush);
        if (charCount == 0)
        {
            return;
        }

        var chars = new char[charCount];
        var written = _utf8.GetChars(bytes, chars, flush);
        _ = _buffer.Append(chars, 0, written);
    }

    private bool DrainSseBlocks()
    {
        var current = _buffer.ToString();
        while (FindBoundary(current) is (var pos, var sepLen))
        {
            var block = current[..pos];
            current = current[(pos + sepLen)..];
            var data = ExtractSseData(block);
            if (data.Length > 0 && MatchesReply(data, expectedRpcId))
            {
                _matched = data;
                _ = _buffer.Clear().Append(current);
                return true;
            }
        }

        _ = _buffer.Clear().Append(current);
        return false;
    }

    private static (int Index, int SeparatorLength)? FindBoundary(string text)
    {
        var lf = text.IndexOf("\n\n", StringComparison.Ordinal);
        var crlf = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        return (lf, crlf) switch
        {
            ( >= 0, >= 0) => lf <= crlf ? (lf, 2) : (crlf, 4),
            ( >= 0, < 0) => (lf, 2),
            ( < 0, >= 0) => (crlf, 4),
            _ => null,
        };
    }

    private static string ExtractSseData(string block)
    {
        var sb = new StringBuilder();
        foreach (var rawLine in block.Split('\n'))
        {
            var line = rawLine.EndsWith('\r') ? rawLine[..^1] : rawLine;
            if (!line.StartsWith("data:", StringComparison.Ordinal))
            {
                continue;
            }

            var value = line[5..];
            if (sb.Length > 0)
            {
                _ = sb.Append('\n');
            }

            _ = sb.Append(value.StartsWith(' ') ? value[1..] : value);
        }

        return sb.ToString();
    }

    private static bool MatchesReply(string text, long expectedId)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            var hasPayload = doc.RootElement.TryGetProperty("result", out _) || doc.RootElement.TryGetProperty("error", out _);
            if (!hasPayload)
            {
                return false;
            }

            return !doc.RootElement.TryGetProperty("id", out var idEl)
                || (idEl.ValueKind == JsonValueKind.Number && idEl.TryGetInt64(out var got) && got == expectedId);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
