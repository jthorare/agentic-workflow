using System.Text;
using System.Text.Json;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch.Usage;

/// <summary>
/// Reads the Codex rollouts for a turn that ended on the usage limit: a 'task_complete' event whose error says 'codex_error_info: usage_limit_exceeded'. A session is matched by the working directory its
/// first line names, and only the end of the file is read.
/// </summary>
/// <param name="roots">The sessions directories: the owner's and each separate agent home's.</param>
internal sealed class CodexLimits(IReadOnlyList<string> roots) : ICodexLimits
{
    private const int TailBytes = 64 * 1024;

    public bool Stopped(string worktree, DateTimeOffset since) =>
        TranscriptFiles.Jsonl(roots, since).Where(path => RunsIn(path, worktree))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .Select(LastTurnHitTheLimit)
            .FirstOrDefault();

    private static bool RunsIn(string path, string worktree)
    {
        try
        {
            using var reader = new StreamReader(path);
            using var document = UsageJson.Parse(reader.ReadLine() ?? string.Empty);
            return document is not null && UsageJson.Object(document.RootElement, "payload") is { } payload && UsageJson.Text(payload, "cwd") is { } cwd
                && (string.Equals(cwd, worktree, StringComparison.Ordinal) || string.Equals(cwd, "/private" + worktree, StringComparison.Ordinal));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // The newest turn event decides: a turn that started after a limit means the session works again.
    private static bool LastTurnHitTheLimit(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            _ = stream.Seek(-Math.Min(stream.Length, TailBytes), SeekOrigin.End);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var limited = false;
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

                limited = UsageJson.Text(payload, "type") switch
                {
                    "task_started" => false,
                    "task_complete" => UsageJson.Object(payload, "error") is { } error && string.Equals(UsageJson.Text(error, "codex_error_info"), "usage_limit_exceeded", StringComparison.Ordinal),
                    _ => limited,
                };
            }

            return limited;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
