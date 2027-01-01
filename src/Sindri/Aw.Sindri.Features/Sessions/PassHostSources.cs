using Aw.Kernel;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Sessions;

/// <summary>What host detection reads in one pass, each source under the pass's deadline. A source that fails or runs late is a problem row and its last answer, or an empty one.</summary>
internal sealed class PassHostSources(SourcePass pass, IProcessTable processes, IUnixSockets sockets, ITmuxServers tmux, ITeamNames teams, ITerminalNames terminals) : IHostSources
{
    private static readonly IReadOnlyDictionary<string, string> _noEnvironment = new Dictionary<string, string>(StringComparer.Ordinal);
    private readonly Dictionary<int, IReadOnlyDictionary<string, string>> _environments = [];
    private readonly Dictionary<int, string?> _socketOf = [];
    private readonly Dictionary<string, int> _serverOf = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TmuxServerView?> _views = new(StringComparer.Ordinal);
    private IReadOnlyDictionary<long, string>? _sockets;

    public IReadOnlyList<TerminalName> Terminals => terminals.All;

    public IReadOnlyList<TeamNames> Teams => field ??= pass.Value("team-names", _ => teams.Read(), []);

    public IReadOnlyDictionary<string, string> Environment(int pid)
    {
        if (!_environments.TryGetValue(pid, out var environment))
        {
            environment = pass.Value("environment", pid, _ => processes.Environment(pid), _noEnvironment);
            _environments[pid] = environment;
        }

        return environment;
    }

    public string? SocketOf(int serverPid)
    {
        if (!_socketOf.TryGetValue(serverPid, out var path))
        {
            path = Find(serverPid);
            _socketOf[serverPid] = path;
            if (path is not null)
            {
                _serverOf[path] = serverPid;
            }
        }

        return path;
    }

    public TmuxServerView? View(string socket)
    {
        if (!_views.TryGetValue(socket, out var view))
        {
            view = Ask(socket);
            _views[socket] = view;
        }

        return view;
    }

    /// <summary>A tmux session whose server didn't answer keeps the place it had, under the same server process only. A server that answered is believed, also when the pane is not in its answer.</summary>
    internal HostInfo Hold(IReadOnlyDictionary<int, ProcessEntry> table, ProcessEntry agent, HostInfo host)
    {
        if (host.Tmux is not { } facts || HostChain.Classify(HostChain.Ancestors(table, agent), Terminals, allowTmux: true)?.Process is not { } server)
        {
            return host;
        }

        if (facts.Socket is { } socket && View(socket) is not null)
        {
            pass.Answers.Keep("tmux-place", agent.Pid, new HeldPlace(server.Pid, server.StartTicks, host));
            return host;
        }

        return pass.Answers.Find<HeldPlace>("tmux-place", agent.Pid) is { } held && held.IsUnder(server, facts.Socket) ? held.Host with { RexBlock = host.RexBlock } : host;
    }

    /// <summary>
    /// A server's socket path doesn't change while it lives, so it is read once for each server process (pid and start ticks) and a read that gave none is no answer.
    /// Its open files have their own part of the pass budget: the agents' open files are read first and must not use it up.
    /// </summary>
    private string? Find(int serverPid)
    {
        if (pass.Answers.Find<string>("tmux-socket", serverPid) is { } known)
        {
            return known;
        }

        var table = _sockets ??= SocketTable();
        var files = pass.Value(ProcessReads.Files, serverPid, _ => processes.OpenFiles(serverPid), [], allowance: "server-files");
        var path = files.Select(Inode).OfType<long>().Select(i => table.GetValueOrDefault(i)).FirstOrDefault(static p => p is not null);
        if (path is not null)
        {
            pass.Answers.Keep("tmux-socket", serverPid, path);
        }

        return path;
    }

    // why: not kept between passes like the other sources: a kernel address is used again, so an old table beside a new server's files could give it another's path
    private IReadOnlyDictionary<long, string> SocketTable()
    {
        var (outcome, table) = pass.Run("unix-sockets", pid: null, _ => sockets.Read());
        if (outcome != SourceOutcome.Done)
        {
            pass.Note("unix-sockets", outcome);
        }

        return table ?? new Dictionary<long, string>();
    }

    /// <summary>'socket:[12345]' is the link a socket file descriptor has; its number is the inode /proc/net/unix lists or the signed 64-bit kernel socket key macOS lsof gives.</summary>
    private static long? Inode(string link) =>
        link.StartsWith("socket:[", StringComparison.Ordinal) && link.EndsWith(']') && long.TryParse(link.AsSpan("socket:[".Length, link.Length - "socket:[".Length - 1), System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var inode) ? inode : null;

    private TmuxServerView? Ask(string socket)
    {
        // A socket named by TMUX has no known server pid: key it by name. GetValueOrDefault gave pid 0, which Prune drops every pass (no process 0),
        // so a read that ignores cancel was started again on every pass (#4735).
        int? server = _serverOf.TryGetValue(socket, out var pid) ? pid : null;
        var (outcome, result) = pass.Run("tmux", server, token => tmux.Read(socket, token));
        if (outcome != SourceOutcome.Done)
        {
            pass.Note("tmux", outcome);
            return null;
        }

        if (result is { IsError: true } failed && failed.Error.Kind == ErrorKind.Timeout)
        {
            pass.Overran("tmux");   // skipped after a timeout: it answers at once, and the server is as slow as before (#7379)
        }

        return result is { IsSuccess: true } ok ? ok.Value : null;   // an unreachable server is not a problem row: the host is still 'tmux', with no place
    }
}
