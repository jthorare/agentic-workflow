using System.Globalization;
using System.Text;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch.Usage;

/// <summary>
/// Reads the Codex rollouts for a turn that ended on the usage limit: a 'task_complete' event whose error says 'codex_error_info: usage_limit_exceeded'. A session is matched by the working directory its
/// first line names, and only the end of the file is read.
/// </summary>
/// <param name="roots">The sessions directories: the owner's first, then each separate agent home's.</param>
internal sealed class CodexLimits(IReadOnlyList<string> roots) : ICodexLimits
{
    private const int TailBytes = 64 * 1024;

    public bool Stopped(string worktree, DateTimeOffset since) =>
        Turns(new HashSet<string>(StringComparer.Ordinal) { worktree }, since) is [{ LimitedAt: not null }, ..];

    public IReadOnlyList<CodexTurn> Turns(IReadOnlySet<string> worktrees, DateTimeOffset since) =>
        [.. TranscriptFiles.Jsonl(roots, since).OrderByDescending(File.GetLastWriteTimeUtc).Select(path => Turn(path, worktrees)).OfType<CodexTurn>()];

    // Null for a rollout of another directory, or one that can't be read.
    private CodexTurn? Turn(string path, IReadOnlySet<string> worktrees)
    {
        try
        {
            using var reader = new StreamReader(path);
            using var document = UsageJson.Parse(reader.ReadLine() ?? string.Empty);
            if (document is null || UsageJson.Object(document.RootElement, "payload") is not { } payload || UsageJson.Text(payload, "cwd") is not { } cwd
                || worktrees.FirstOrDefault(w => string.Equals(cwd, w, StringComparison.Ordinal) || string.Equals(cwd, "/private" + w, StringComparison.Ordinal)) is not { } worktree)
            {
                return null;
            }

            var own = path.StartsWith(roots[0].TrimEnd('/') + "/", StringComparison.Ordinal);
            return new CodexTurn(UsageJson.Text(payload, "id"), worktree, LastTurnLimitAt(path), own);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The newest turn event decides: a turn that started after a limit means the session works again.
    private static DateTimeOffset? LastTurnLimitAt(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        _ = stream.Seek(-Math.Min(stream.Length, TailBytes), SeekOrigin.End);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        DateTimeOffset? limitedAt = null;
        while (reader.ReadLine() is { } line)
        {
            if (!line.Contains("\"task_", StringComparison.Ordinal))
            {
                continue;
            }

            using var document = UsageJson.Parse(line);
            if (document is null || UsageJson.Object(document.RootElement, "payload") is not { } payload)
            {
                continue;
            }

            limitedAt = UsageJson.Text(payload, "type") switch
            {
                "task_started" => null,
                "task_complete" => HitTheLimit(payload) ? At(UsageJson.Text(document.RootElement, "timestamp"), path) : null,
                _ => limitedAt,
            };
        }

        return limitedAt;
    }

    private static bool HitTheLimit(System.Text.Json.JsonElement payload) =>
        UsageJson.Object(payload, "error") is { } error && string.Equals(UsageJson.Text(error, "codex_error_info"), "usage_limit_exceeded", StringComparison.Ordinal);

    // why: a line with no time was written no later than the file
    private static DateTimeOffset At(string? timestamp, string path) =>
        DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : new DateTimeOffset(File.GetLastWriteTimeUtc(path));
}
