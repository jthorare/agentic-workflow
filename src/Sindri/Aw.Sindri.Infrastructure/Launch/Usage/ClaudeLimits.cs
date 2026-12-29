using System.Text;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Infrastructure.Launch.Usage;

/// <summary>
/// Reads the end of a Claude Code transcript for a turn that ended on a usage or billing limit: an assistant entry with 'isApiErrorMessage' and the error
/// 'rate_limit' or 'billing_error', the two the StopFailure hook of a launched session marks.
/// </summary>
/// <param name="roots">The projects directories: the owner's, then each separate agent home's.</param>
internal sealed class ClaudeLimits(IReadOnlyList<string> roots) : IClaudeLimits
{
    private const int TailBytes = 64 * 1024;

    public DateTimeOffset? LimitedAt(SessionId session)
    {
        try
        {
            var name = session.Value + ".jsonl";
            var newest = roots.Where(Directory.Exists).SelectMany(static r => Directory.EnumerateDirectories(r)).Select(d => Path.Combine(d, name)).Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            return newest is null ? null : LastTurnLimitAt(newest);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The newest prompt or answer decides: one after a limit means the session works again.
    private static DateTimeOffset? LastTurnLimitAt(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        _ = stream.Seek(-Math.Min(stream.Length, TailBytes), SeekOrigin.End);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        DateTimeOffset? limitedAt = null;
        while (reader.ReadLine() is { } line)
        {
            using var document = UsageJson.Parse(line);
            if (document is not null && IsTurn(document.RootElement))
            {
                limitedAt = HitTheLimit(document.RootElement) ? UsageJson.Timestamp(document.RootElement) ?? new DateTimeOffset(File.GetLastWriteTimeUtc(path)) : null;
            }
        }

        return limitedAt;
    }

    // why: a subagent's entries and the CLI's own notes are not the session's turns
    private static bool IsTurn(System.Text.Json.JsonElement line) =>
        UsageJson.Text(line, "type") is "user" or "assistant" && !IsSet(line, "isSidechain") && !IsSet(line, "isMeta") && !IsCommand(line);

    // why: '/login', '/usage' and '/model' are written as the user's entries and ask the model nothing; a custom command's answer is a turn of its own
    private static bool IsCommand(System.Text.Json.JsonElement line) =>
        UsageJson.Text(line, "type") is "user" && UsageJson.Object(line, "message") is { } message && UsageJson.Text(message, "content") is { } text
        && (text.StartsWith("<command-name>", StringComparison.Ordinal) || text.StartsWith("<command-message>", StringComparison.Ordinal) || text.StartsWith("<local-command-", StringComparison.Ordinal));

    private static bool HitTheLimit(System.Text.Json.JsonElement line) =>
        IsSet(line, "isApiErrorMessage") && UsageJson.Text(line, "error") is "rate_limit" or "billing_error";

    private static bool IsSet(System.Text.Json.JsonElement line, string name) =>
        line.TryGetProperty(name, out var found) && found.ValueKind == System.Text.Json.JsonValueKind.True;
}
