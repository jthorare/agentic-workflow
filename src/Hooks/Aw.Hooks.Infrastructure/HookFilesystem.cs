using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;

namespace Aw.Hooks.Infrastructure;

/// <summary>
/// Filesystem adapter for 'aw-hook': enforces installed-hooks-dir containment for 'aw-hook exec',
/// extracts last assistant text from Cursor transcripts (tail up to 1 MiB), and supports 'AW_HOOK_CAPTURE_DIR'.
/// </summary>
internal sealed class HookFilesystem(HooksSettings settings, IHookJsonEngine json, TimeProvider clock) : IHookFilesystem
{
    private const int TranscriptTailBytes = 1_048_576;

    private readonly HooksSettings _settings = settings;
    private readonly IHookJsonEngine _json = json;
    private readonly TimeProvider _clock = clock;
    private int _captureCounter;

    public ScriptResolution ResolveHookScript(string scriptPath)
    {
        if (string.IsNullOrWhiteSpace(scriptPath))
        {
            return new ScriptResolution(Allowed: false, ResolvedPath: null, FailOpenCauses.ArgsInvalid, "Missing hook script path.");
        }

        var hooksDir = _settings.InstalledHooksDirectory();
        if (string.IsNullOrEmpty(hooksDir))
        {
            return new ScriptResolution(Allowed: false, ResolvedPath: null, FailOpenCauses.HookScriptMissing, "Installed hooks directory is not configured.");
        }

        var canonicalRoot = ResolveCanonicalPath(hooksDir);
        var candidate = Path.IsPathRooted(scriptPath) ? scriptPath : Path.Combine(canonicalRoot, scriptPath);
        if (!File.Exists(candidate))
        {
            return new ScriptResolution(Allowed: false, ResolvedPath: null, FailOpenCauses.HookScriptMissing, $"adapter: hook script not found: {candidate}");
        }

        var canonicalTarget = ResolveCanonicalPath(candidate);
        if (!IsInsideDirectory(canonicalTarget, canonicalRoot))
        {
            return new ScriptResolution(Allowed: false, ResolvedPath: null, FailOpenCauses.ScriptOutsideHooksDir, $"Refused script outside installed hooks directory: {scriptPath}");
        }

        return new ScriptResolution(Allowed: true, canonicalTarget, FailOpenCause: null, ErrorMessage: null);
    }

    public bool DirectoryExists(string? directoryPath) =>
        !string.IsNullOrEmpty(directoryPath) && Directory.Exists(directoryPath);

    public string? ReadLastCursorAssistantText(string? transcriptPath)
    {
        if (string.IsNullOrEmpty(transcriptPath) || !SafeRegularFile.IsRegularExistingFile(transcriptPath))
        {
            return null;
        }

        try
        {
            var tail = ReadTailText(transcriptPath, TranscriptTailBytes);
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

    private static string ReadTailText(string path, int maxBytes)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (fs.Length > maxBytes)
        {
            _ = fs.Seek(-maxBytes, SeekOrigin.End);
        }

        using var reader = new StreamReader(fs, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string ResolveCanonicalPath(string path)
    {
        var full = Path.GetFullPath(path);
        return ResolveAllLinks(full).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private static string ResolveAllLinks(string fullPath)
    {
        if (File.Exists(fullPath))
        {
            var fileTarget = File.ResolveLinkTarget(fullPath, returnFinalTarget: true)?.FullName ?? fullPath;
            var parent = Path.GetDirectoryName(fileTarget);
            var leaf = Path.GetFileName(fileTarget);
            return !string.IsNullOrEmpty(parent) ? Path.Combine(ResolveDirectoryChain(parent), leaf) : fileTarget;
        }

        return ResolveDirectoryChain(fullPath);
    }

    private static string ResolveDirectoryChain(string dirPath)
    {
        var current = Path.GetFullPath(dirPath);
        var segments = new Stack<string>();
        while (!string.IsNullOrEmpty(current))
        {
            if (Directory.Exists(current))
            {
                var resolved = Directory.ResolveLinkTarget(current, returnFinalTarget: true)?.FullName ?? current;
                var parent = Path.GetDirectoryName(resolved);
                if (string.IsNullOrEmpty(parent) || string.Equals(parent, resolved, StringComparison.Ordinal))
                {
                    return CombineStack(resolved, segments);
                }

                return CombineStack(Path.Combine(ResolveDirectoryChain(parent), Path.GetFileName(resolved)), segments);
            }

            var nextParent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(nextParent) || string.Equals(nextParent, current, StringComparison.Ordinal))
            {
                return CombineStack(current, segments);
            }

            segments.Push(Path.GetFileName(current));
            current = nextParent;
        }

        return dirPath;
    }

    private static string CombineStack(string root, Stack<string> segments)
    {
        var acc = root;
        while (segments.Count > 0)
        {
            acc = Path.Combine(acc, segments.Pop());
        }

        return acc;
    }

    private static bool IsInsideDirectory(string candidate, string root)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(candidate, root, comparison))
        {
            return false;
        }

        return candidate.StartsWith(root + Path.DirectorySeparatorChar, comparison);
    }
}
