using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Health;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Lanes;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Infrastructure.Files;

/// <summary>
/// ILaneSessions from the pane's process tree: the pane's pid and its descendants are looked up in Claude Code's sessions directory
/// (&lt;pid&gt;.json holds the current "sessionId", the "status" and, in epoch milliseconds, "sessionSince" once the session changed, else only "startedAt").
/// </summary>
/// <param name="pane">The lanes' tmux sessions.</param>
/// <param name="processes">The process table.</param>
/// <param name="directory">Claude Code's sessions directory.</param>
internal sealed class PaneLaneSessions(ILanePane pane, IProcessTable processes, string directory) : ILaneSessions
{
    // Best effort: a lane that can't be read has no known id.
    public async ValueTask<Result<SessionId?>> Current(string session, CancellationToken cancellationToken)
    {
        var read = await Read(session, cancellationToken).ConfigureAwait(false);
        return Results.Success(read.IsSuccess ? read.Value?.Session : null);
    }

    // The nearest Claude under the pane.
    public async ValueTask<Result<LaneClaude?>> Read(string session, CancellationToken cancellationToken)
    {
        var root = await pane.PanePid(session, cancellationToken).ConfigureAwait(false);
        if (root.IsError)
        {
            return root.Error;
        }

        if (root.Value is not { } start)
        {
            return Results.Success<LaneClaude?>(value: null);
        }

        var table = await processes.Snapshot(cancellationToken).ConfigureAwait(false);
        return table.IsError ? table.Error : await Nearest(start, table.Value.Processes, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<LaneClaude?>> Nearest(int start, IReadOnlyList<ProcessInfo> table, CancellationToken cancellationToken)
    {
        var queue = new Queue<int>([start]);
        var seen = new HashSet<int>();
        while (queue.Count > 0)
        {
            var pid = queue.Dequeue();
            if (!seen.Add(pid))
            {
                continue;
            }

            // A record that can't be read ends the search: the Claude below this one, if any, is not the lane's.
            var found = await Record(pid, cancellationToken).ConfigureAwait(false);
            if (found.IsError || found.Value is not null)
            {
                return found;
            }

            foreach (var child in table.Where(p => p.Ppid == pid))
            {
                queue.Enqueue(child.Pid);
            }
        }

        return Results.Success<LaneClaude?>(value: null);
    }

    // What the process's sessions record says; null when it has none or the record names no session.
    private async ValueTask<Result<LaneClaude?>> Record(int pid, CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, pid.ToString(CultureInfo.InvariantCulture) + ".json");
        try
        {
            if (!File.Exists(path))
            {
                return Results.Success<LaneClaude?>(value: null);
            }

            using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false));
            return Results.Success(Parse(document.RootElement));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return MetaErrors.HostUnreadable.With($"{path}: {exception.Message}");
        }
    }

    private static LaneClaude? Parse(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object && Text(root, "sessionId") is { } id
            ? new LaneClaude(SessionId.From(id), Text(root, "status"), Time(root, "sessionSince") ?? Time(root, "startedAt"))
            : null;

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;

    private static DateTimeOffset? Time(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var milliseconds) && milliseconds is > 0 and <= LatestTime
            ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)
            : null;

    // The year 9999, the last time a DateTimeOffset holds; anything above is not a time.
    private const long LatestTime = 253_402_300_799_999;
}
