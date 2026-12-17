using System.Text.Json;
using Aw.Kernel;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Lanes;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Infrastructure.Files;

/// <summary>
/// ILaneSessions from the pane's process tree: the pane's pid and its descendants are looked up in Claude Code's sessions directory
/// (&lt;pid&gt;.json holds the current "sessionId" and the "status"). Best effort: anything that can't be read answers null.
/// </summary>
/// <param name="pane">The lanes' tmux sessions.</param>
/// <param name="processes">The process table.</param>
/// <param name="directory">Claude Code's sessions directory.</param>
internal sealed class PaneLaneSessions(ILanePane pane, IProcessTable processes, string directory) : ILaneSessions
{
    public async ValueTask<Result<SessionId?>> Current(string session, CancellationToken cancellationToken) =>
        Results.Success((await Find(session, cancellationToken).ConfigureAwait(false))?.Session);

    public async ValueTask<Result<string?>> Status(string session, CancellationToken cancellationToken) =>
        Results.Success((await Find(session, cancellationToken).ConfigureAwait(false))?.Status);

    public async ValueTask<Result<LaneClaude?>> Read(string session, CancellationToken cancellationToken) =>
        Results.Success(await Find(session, cancellationToken).ConfigureAwait(false) is { } claude ? new LaneClaude(claude.Session, claude.Status, Since: null) : null);

    private sealed record Claude(SessionId Session, string? Status);

    // The nearest Claude under the pane with a readable record; null when there is none.
    private async ValueTask<Claude?> Find(string session, CancellationToken cancellationToken)
    {
        var root = await pane.PanePid(session, cancellationToken).ConfigureAwait(false);
        if (root.IsError || root.Value is not { } start)
        {
            return null;
        }

        var table = await processes.Snapshot(cancellationToken).ConfigureAwait(false);
        if (table.IsError)
        {
            return null;
        }

        var queue = new Queue<int>([start]);
        var seen = new HashSet<int>();
        while (queue.Count > 0)
        {
            var pid = queue.Dequeue();
            if (!seen.Add(pid))
            {
                continue;
            }

            if (await Read(pid, cancellationToken).ConfigureAwait(false) is { } claude)
            {
                return claude;
            }

            foreach (var child in table.Value.Processes.Where(p => p.Ppid == pid))
            {
                queue.Enqueue(child.Pid);
            }
        }

        return null;
    }

    private async ValueTask<Claude?> Read(int pid, CancellationToken cancellationToken)
    {
        try
        {
            var path = Path.Combine(directory, pid.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".json");
            if (!File.Exists(path))
            {
                return null;
            }

            using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false));
            return document.RootElement.ValueKind == JsonValueKind.Object && Text(document.RootElement, "sessionId") is { } id
                ? new Claude(SessionId.From(id), Text(document.RootElement, "status"))
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;
}
