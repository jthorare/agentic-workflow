using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>
/// The aw:fleet hook's state files (collector spec §4.1 step 4, §5.4): read from &lt;root&gt;/&lt;provider&gt;/*.json for the discovered providers, and pruned
/// here and nowhere else. A file only counts when it validates against the schema's rules. The collector reads them twice every 2 s, so a file whose time and
/// size did not move since it was parsed is not opened again (#5742).
/// </summary>
/// <param name="root">The fleet directory ($AW_FLEET_DIR, default $AW_STATE_DIR/fleet).</param>
/// <param name="providers">The providers whose directories are read and pruned.</param>
/// <param name="pruning">False under a test override: nothing is deleted.</param>
/// <param name="clock">The clock that says whether a file was written just now; null is the system's.</param>
internal sealed class FleetStateFiles(string root, IReadOnlyList<AgentId> providers, bool pruning, TimeProvider? clock = null) : IFleetStates
{
    internal const string Marker = ".aw-fleet";
    internal const int MaxPerProvider = 512;
    private const string RexBlockName = "REX_BLOCK";
    internal static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    private const int MaxRemembered = 8192;

    /// <summary>A file written more recently than this is parsed again even when its time and size are the same: two writes can share one clock tick.</summary>
    private static readonly TimeSpan _settled = TimeSpan.FromSeconds(2);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, (DateTime At, long Length, FleetStateFile? State)> _parsed = new(StringComparer.Ordinal);   // concurrent: a read that overran its budget goes on beside the next one

    private static readonly System.Text.Json.JsonSerializerOptions _json = AwJson.CreateOptions(SessionsJsonContext.Default);

    public Result<IReadOnlyList<FleetStateFile>> Read(CancellationToken cancellationToken)
    {
        var found = new List<FleetStateFile>();
        foreach (var provider in providers)
        {
            found.AddRange(Valid(provider).Select(static v => v.State));
        }

        return found;
    }

    public Result<IReadOnlyList<FleetStateFile>> Read(IReadOnlyCollection<SessionRef> sessions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        if (sessions.Count == 0)
        {
            return Array.Empty<FleetStateFile>();
        }

        var allowed = providers.ToHashSet();
        var found = new List<FleetStateFile>(sessions.Count);
        foreach (var session in sessions)
        {
            if (!allowed.Contains(session.Provider))
            {
                continue;
            }

            var path = Path.Combine(root, session.Provider.Value, session.Id.Value + ".json");
            if (One(path, session.Provider) is { } state && state.Session == session.Id)
            {
                found.Add(state);
            }
        }

        return found;
    }

    public int Prune(IReadOnlyCollection<SessionRef> live, DateTimeOffset now)
    {
        if (!pruning || InsideGitWorkTree(root))
        {
            return 0;
        }

        var deleted = 0;
        foreach (var provider in providers.Where(p => Directory.Exists(Path.Combine(root, p.Value)) && Safe(Path.Combine(root, p.Value))))
        {
            var all = Valid(provider);
            var dead = all.Where(v => !live.Contains(new SessionRef(provider, v.State.Session))).OrderBy(static v => v.State.At).ToList();
            var overCap = Math.Max(0, all.Count - MaxPerProvider);
            deleted += dead.Where((v, index) => now - v.State.At > Retention || index < overCap).Count(static v => Delete(v.Path));
        }

        return deleted;
    }

    private static bool Delete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool Safe(string directory) =>
        File.Exists(Path.Combine(directory, Marker))
        && (OperatingSystem.IsWindows() || FileModes.TryRead(directory) == (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute));

    private static bool InsideGitWorkTree(string path)
    {
        for (var dir = new DirectoryInfo(Path.GetFullPath(path)); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, ".git")) || File.Exists(Path.Combine(dir.FullName, ".git")))
            {
                return true;
            }
        }

        return false;
    }

    private List<(FleetStateFile State, string Path)> Valid(AgentId provider)
    {
        var directory = Path.Combine(root, provider.Value);
        var files = new List<(FleetStateFile, string)>();
        string[] names;
        try
        {
            names = Directory.Exists(directory) ? [.. Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal).Take(MaxPerProvider * 2)] : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return files;
        }

        foreach (var name in names)
        {
            if (One(name, provider) is { } state)
            {
                files.Add((state, name));
            }
        }

        return files;
    }

    private FleetStateFile? One(string path, AgentId provider)
    {
        byte[] bytes;
        var file = new FileInfo(path);
        try
        {
            if (!file.Exists)
            {
                _ = _parsed.TryRemove(path, out _);
                return null;
            }

            if (_parsed.TryGetValue(path, out var known) && known.At == file.LastWriteTimeUtc && known.Length == file.Length)
            {
                return known.State;
            }

            bytes = File.ReadAllBytes(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var read = AwJson.Deserialize<FleetStateDocument>(bytes, _json);
        var state = read.IsError ? null : Map(read.Value, provider);
        Remember(path, file, state);
        return state;
    }

    // why: the time and size were taken before the read, so a file replaced in between has another time on the next pass. A link's own time says nothing about its target
    private void Remember(string path, FileInfo file, FleetStateFile? state)
    {
        if (file.LinkTarget is not null || _clock.GetUtcNow().UtcDateTime - file.LastWriteTimeUtc <= _settled)
        {
            return;
        }

        if (_parsed.Count >= MaxRemembered)
        {
            _parsed.Clear();
        }

        _parsed[path] = (file.LastWriteTimeUtc, file.Length, state);
    }

    private static FleetStateFile? Map(FleetStateDocument d, AgentId provider)
    {
        if (d.Schema != 1 || d.Provider != provider.Value || !SessionId.TryFrom(d.SessionId, out var session) || State(d.State) is not { } state || !Fits(d))
        {
            return null;
        }

        return new FleetStateFile(provider, session, state, d.At)
        {
            Reason = d.Reason is null ? null : Reason(d.Reason),
            Tool = d.Tool,
            ToolAt = d.ToolAt,
            Cwd = d.Cwd,
            Transcript = d.Transcript,
            AgentPid = d.AgentPid,
            AgentStartTicks = d.AgentStartTicks,
            Env = Env(d.Env),
        };
    }

    // An asking state has a reason and no other state does; the tool fits the state; the agent's pid and start ticks come together.
    private static bool Fits(FleetStateDocument d) =>
        string.Equals(d.State, "asking", StringComparison.Ordinal) == (d.Reason is not null) && ToolFits(d) && (d.AgentPid is null) == (d.AgentStartTicks is null);

    // The allowlisted names only, and a REX_BLOCK only when it is a well-formed Rex id.
    private static IReadOnlyDictionary<string, string> Env(IReadOnlyDictionary<string, string>? env) => env is null
        ? new Dictionary<string, string>(StringComparer.Ordinal)
        : EnvironmentAllowlist.Filter(env.Where(static e => !string.Equals(e.Key, RexBlockName, StringComparison.Ordinal) || RexBlockId.IsValid(e.Value)));

    // A tool rides an approval ask (no toolAt) or a running session (with toolAt); toolAt never stands alone.
    private static bool ToolFits(FleetStateDocument d) => d.Tool is null
        ? d.ToolAt is null
        : string.Equals(d.State, "asking", StringComparison.Ordinal)
            ? string.Equals(d.Reason, "approval", StringComparison.Ordinal) && d.ToolAt is null
            : string.Equals(d.State, "running", StringComparison.Ordinal) && d.ToolAt is not null;

    private static HookState? State(string text) => text switch
    {
        "running" => HookState.Running,
        "asking" => HookState.Asking,
        "idle" => HookState.Idle,
        "ended" => HookState.Ended,
        _ => null,
    };

    private static AskingReason? Reason(string text) => text switch
    {
        "approval" => AskingReason.Approval,
        "input" => AskingReason.Input,
        "auth" => AskingReason.Auth,
        _ => null,
    };
}
