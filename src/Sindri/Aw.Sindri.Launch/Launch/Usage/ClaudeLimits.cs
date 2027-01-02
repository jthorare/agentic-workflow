using Aw.Sindri.Infrastructure.Sandbox;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sandbox.Credentials;

namespace Aw.Sindri.Infrastructure.Launch.Usage;

/// <summary>
/// Reads Claude Code transcripts for a turn that ended on a local-proxy outage (<c lang="text">API Error: 400 unknown provider for model</c>),
/// which Claude writes as a synthetic assistant line when every account for the model is disabled. Matches main (non-subagent) sessions by <c lang="text">cwd</c>
/// and reads only the tail of the newest file.
/// </summary>
/// <param name="roots">The projects directories: the owner's and the separate agent home's.</param>
internal sealed class ClaudeLimits(IReadOnlyList<string> roots)
{
    private const int TailBytes = 64 * 1024;
    private const int HeaderLines = 10;

    /// <summary>The owner's and the separate agent home's Claude Code projects directories.</summary>
    internal static string[] Roots(Func<string, string?> environment, SindriFolders settings)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var claude = environment("CLAUDE_CONFIG_DIR") is { } dir && !string.IsNullOrWhiteSpace(dir) ? dir.Trim() : Path.Combine(home, ".claude");
        return [Path.Combine(claude, "projects"), $"{AgentHomes.For(settings.Home, AgentId.From("claude-code"))}/projects"];
    }

    /// <summary>Whether the newest main Claude Code session running in <paramref name="worktree"/> since <paramref name="since"/> ended on the local-proxy outage error.</summary>
    internal bool Stopped(string worktree, DateTimeOffset since) =>
        TranscriptFiles.Jsonl(roots, since)
            .Where(path => !IsSubagentPath(path) && RunsIn(path, worktree))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .Select(path => LastTurnHitOutage(path, since))
            .FirstOrDefault();

    private static bool IsSubagentPath(string path) =>
        path.Contains("/subagents/", StringComparison.OrdinalIgnoreCase)
        || path.Contains("\\subagents\\", StringComparison.OrdinalIgnoreCase);

    private static bool RunsIn(string path, string worktree)
    {
        try
        {
            using var reader = new StreamReader(path);
            for (var i = 0; i < HeaderLines && reader.ReadLine() is { } line; i++)
            {
                if (!line.Contains("\"cwd\"", StringComparison.Ordinal))
                {
                    continue;
                }

                using var document = UsageJson.Parse(line);
                if (document is not null && UsageJson.Text(document.RootElement, "cwd") is { } cwd)
                {
                    return string.Equals(cwd, worktree, StringComparison.Ordinal)
                        || string.Equals(cwd, "/private" + worktree, StringComparison.Ordinal);
                }
            }

            return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // The newest spoken turn decides: a new user prompt or a normal assistant reply clears an earlier outage.
    private static bool LastTurnHitOutage(string path, DateTimeOffset since)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var trimmed = stream.Length > TailBytes;
            _ = stream.Seek(-Math.Min(stream.Length, TailBytes), SeekOrigin.End);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            if (trimmed)
            {
                _ = reader.ReadLine();
            }

            var limited = false;
            while (reader.ReadLine() is { } line)
            {
                limited = NextState(line, since, limited);
            }

            return limited;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool NextState(string line, DateTimeOffset since, bool current)
    {
        if (!line.Contains("\"type\"", StringComparison.Ordinal))
        {
            return current;
        }

        using var document = UsageJson.Parse(line);
        if (document is null)
        {
            return current;
        }

        var root = document.RootElement;
        if (root.TryGetProperty("isSidechain", out var sidechain) && sidechain.ValueKind == JsonValueKind.True)
        {
            return current;
        }

        return UsageJson.Text(root, "type") switch
        {
            "user" => false,
            "assistant" => IsOutageAssistant(root, since),
            _ => current,
        };
    }

    private static bool IsOutageAssistant(JsonElement root, DateTimeOffset since)
    {
        if (UsageJson.Text(root, "timestamp") is { } stamp
            && DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
            && at < since)
        {
            return false;
        }

        var isSynthetic = (root.TryGetProperty("isApiErrorMessage", out var flag) && flag.ValueKind == JsonValueKind.True)
            || (UsageJson.Object(root, "message") is { } message && string.Equals(UsageJson.Text(message, "model"), "<synthetic>", StringComparison.Ordinal));
        if (!isSynthetic)
        {
            return false;
        }

        var text = AssistantText(root);
        return text.Contains("400", StringComparison.Ordinal)
            && text.Contains("unknown provider for model", StringComparison.OrdinalIgnoreCase);
    }

    private static string AssistantText(JsonElement root)
    {
        if (UsageJson.Object(root, "message") is not { } message || !message.TryGetProperty("content", out var content))
        {
            return string.Empty;
        }

        if (content.ValueKind == JsonValueKind.String)
        {
            return content.GetString() ?? string.Empty;
        }

        if (content.ValueKind != JsonValueKind.Array)
        {
            return string.Empty;
        }

        var text = new StringBuilder();
        foreach (var block in content.EnumerateArray())
        {
            if (block.ValueKind == JsonValueKind.Object && UsageJson.Text(block, "text") is { Length: > 0 } part)
            {
                _ = text.Append(part);
            }
        }

        return text.ToString();
    }
}
