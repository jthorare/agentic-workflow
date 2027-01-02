using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Infrastructure;

/// <summary>
/// Filesystem adapter for 'aw-hook': extracts last assistant text from Cursor transcripts (tail up to 1 MiB), and supports 'AW_HOOK_CAPTURE_DIR'.
/// </summary>
internal sealed class HookFilesystem(HooksSettings settings, IHookJsonEngine json, TimeProvider clock) : IHookFilesystem
{

    private readonly HooksSettings _settings = settings;
    private readonly IHookJsonEngine _json = json;
    private readonly TimeProvider _clock = clock;
    private int _captureCounter;

    public string? ReadLastCursorAssistantText(string? transcriptPath)
    {
        if (string.IsNullOrEmpty(transcriptPath) || !SafeRegularFile.IsRegularExistingFile(transcriptPath))
        {
            return null;
        }

        try
        {
            if (SafeRegularFile.ReadTranscript(transcriptPath, fallback: false) is not { Text: var tail })
            {
                return null;
            }

            var lines = tail.Split('\n');
            for (var i = lines.Length - 1; i >= 0; i--)
            {
                var line = lines[i].Trim();
                if (!line.Contains("\"role\":\"assistant\"", StringComparison.Ordinal)
                    || !line.Contains("\"type\":\"text\"", StringComparison.Ordinal))
                {
                    continue;
                }

                var extracted = ExtractAssistantContent(line);
                if (extracted is not null)
                {
                    return extracted;
                }
            }

            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void CaptureRawPayload(ProviderKind provider, string rawPayload)
    {
        var captureDir = _settings.CaptureDirectory();
        if (string.IsNullOrEmpty(captureDir) || !Directory.Exists(captureDir))
        {
            return;
        }

        try
        {
            var seq = Interlocked.Increment(ref _captureCounter);
            var name = string.Create(
                CultureInfo.InvariantCulture,
                $"{ProviderKindNames.ToWireName(provider)}.{_clock.GetUtcNow().ToUnixTimeSeconds()}.{Environment.ProcessId}.{seq}.json");
            var path = Path.Combine(captureDir, name);
            var opts = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
            };
            if (!OperatingSystem.IsWindows())
            {
                opts.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }

            using var stream = new FileStream(path, opts);
            var bytes = Encoding.UTF8.GetBytes(rawPayload);
            stream.Write(bytes);
        }
        catch (Exception)
        {
            return;
        }
    }

    private string? ExtractAssistantContent(string line)
    {
        var parsed = _json.ParseObject(line);
        if (!parsed.IsSuccess)
        {
            return null;
        }

        using var doc = parsed.Value;
        if (!TryGetContentElement(doc.RootElement, out var content))
        {
            return null;
        }

        return content.ValueKind switch
        {
            JsonValueKind.String => content.GetString(),
            JsonValueKind.Array => JoinTextParts(content),
            JsonValueKind.Undefined or JsonValueKind.Object or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null => null,
            _ => null,
        };
    }

    private static bool TryGetContentElement(JsonElement root, out JsonElement content)
    {
        if (root.TryGetProperty("message", out var msg)
            && msg.ValueKind == JsonValueKind.Object
            && msg.TryGetProperty("content", out content))
        {
            return true;
        }

        content = default;
        return false;
    }

    private static string? JoinTextParts(JsonElement contentArray)
    {
        var parts = new List<string>();
        foreach (var item in contentArray.EnumerateArray())
        {
            if (TryReadTextPart(item) is { } text)
            {
                parts.Add(text);
            }
        }

        return parts.Count > 0 ? string.Join('\n', parts) : null;
    }

    private static string? TryReadTextPart(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!item.TryGetProperty("type", out var t) || t.ValueKind != JsonValueKind.String || !string.Equals(t.GetString(), "text", StringComparison.Ordinal))
        {
            return null;
        }

        return item.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;
    }
}
