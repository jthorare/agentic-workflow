using System.Text.Json;
using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Lanes;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Testing;

/// <summary>The in-memory ILaneSessions: sessions are scripted per test, or changed by a hook when a test needs a /clear to take effect.</summary>
public sealed class InMemoryLaneSessions : ILaneSessions
{
    private readonly Dictionary<string, (SessionId Id, DateTimeOffset? Since)> _current = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _statuses = new(StringComparer.Ordinal);
    private readonly HashSet<string> _unreadable = new(StringComparer.Ordinal);

    /// <summary>Starts a Claude in a lane's pane the way the real adapter finds it: its sessions record holds the id; one without an id gives none, and one that isn't JSON can't be read.</summary>
    /// <param name="session">The tmux session name.</param>
    /// <param name="depth">How far below the pane's own process the Claude runs (the fake does not need it).</param>
    /// <param name="record">The content of the Claude's sessions record.</param>
    public void Start(string session, int depth, string record)
    {
        _ = depth;
        try
        {
            using var document = JsonDocument.Parse(record);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Text(root, "sessionId") is not { } id)
            {
                return;
            }

            Set(session, id, Time(root, "sessionSince") ?? Time(root, "startedAt"));
            if (Text(root, "status") is { } status)
            {
                SetStatus(session, status);
            }
        }
        catch (JsonException)
        {
            SetUnreadable(session, unreadable: true);
        }
    }

    /// <summary>Sets the id the lane's Claude runs now.</summary>
    /// <param name="session">The tmux session name.</param>
    /// <param name="id">The session id.</param>
    /// <param name="since">When that session started; null when its record does not say.</param>
    public void Set(string session, string id, DateTimeOffset? since = null) => _current[session] = (SessionId.From(id), since);

    /// <summary>Sets what the lane's Claude reports it is doing ("busy", "waiting", "idle", "shell"); until then it reports nothing.</summary>
    /// <param name="session">The tmux session name.</param>
    /// <param name="status">The status.</param>
    public void SetStatus(string session, string status) => _statuses[session] = status;

    /// <summary>Makes the lane's Claude unreadable, as when tmux does not answer in time or its record is half written; or readable again.</summary>
    /// <param name="session">The tmux session name.</param>
    /// <param name="unreadable">Whether reads fail from now on.</param>
    public void SetUnreadable(string session, bool unreadable) =>
        _ = unreadable ? _unreadable.Add(session) : _unreadable.Remove(session);

    /// <summary>Ends the lane's Claude: it reports no session id any more.</summary>
    /// <param name="session">The tmux session name.</param>
    public void End(string session) => _current.Remove(session);

    /// <inheritdoc />
    public ValueTask<Result<SessionId?>> Current(string session, CancellationToken cancellationToken) =>
        Done.Of(Found(session)?.Session);

    /// <summary>Runs after a lane's Claude was read, with its tmux session name, as when the lane moves on right after the look.</summary>
    public Action<string>? AfterRead { get; set; }

    /// <inheritdoc />
    public ValueTask<Result<LaneClaude?>> Read(string session, CancellationToken cancellationToken)
    {
        var read = _unreadable.Contains(session)
            ? Done.Failed<LaneClaude?>(MetaErrors.HostUnreadable.With("the sessions record of " + session + " is half written"))
            : Done.Of(Found(session));
        AfterRead?.Invoke(session);
        return read;
    }

    private LaneClaude? Found(string session) =>
        !_unreadable.Contains(session) && _current.TryGetValue(session, out var now) ? new LaneClaude(now.Id, _statuses.GetValueOrDefault(session), now.Since) : null;

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text ? text : null;

    private static DateTimeOffset? Time(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var milliseconds) ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds) : null;
}
