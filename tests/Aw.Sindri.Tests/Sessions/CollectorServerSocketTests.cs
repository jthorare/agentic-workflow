using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Sessions;
using Aw.Sindri.Testing.Launch;
using static Aw.Sindri.Tests.Sessions.SessionData;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>
/// A tmux server's socket path takes two reads on macOS: every unix socket, and the server's open files (#6542). Each agent with no session record has its own open
/// files read first, and all reads of a source stay inside one pass budget. Scope 'own' and no TMUX in the environment: the socket is all that lists a session.
/// </summary>
public sealed class CollectorServerSocketTests : IDisposable
{
    private const string Own = "/home/sindri/tmux";
    private const string Socket = Own + "/tmux-501/default";
    private const int Server = 400;
    private static readonly TimeSpan _budget = TimeSpan.FromMilliseconds(500);
    private static readonly int[] _agents = [501, 502, 503, 504, 505, 506];

    private readonly LateSources _sources = new();

    public void Dispose() => _sources.Dispose();

    private CollectorHarness Collector()
    {
        _sources.Sockets[7] = Socket;
        Start(ticks: 90);
        foreach (var pid in _agents)
        {
            _ = _sources.Table.With(Proc(pid, Server, "codex", argv0: "codex"), cwd: "/w/api");
        }

        _ = _sources.Tmux.With(Socket, new TmuxServerView([.. _agents.Select(static pid => new TmuxPane(pid, "wall", 0, pid - 501, "%" + (pid - 501).ToString(System.Globalization.CultureInfo.InvariantCulture)))], []));
        return new CollectorHarness(
            SessionSettings.Defaults with { Scope = SessionScope.Own, OwnTmuxDirectory = Own },
            _sources,
            records: _sources,
            fleet: _sources,
            hosts: new SessionHosts(_sources, _sources, _sources, new FakeTeamNames(), new FakeTerminalNames(), new FakeLaunchFiles()));
    }

    private void Start(long ticks) => _ = _sources.Table.With(Proc(Server, 1, "tmux: server", ticks: ticks), files: ["socket:[7]"]);

    private static int WithSocket(CollectorHarness c) => c.Snapshot.Current!.Sessions.Count(static s => s.Host.Tmux is { Pane: not null } tmux && string.Equals(tmux.Socket, Socket, StringComparison.Ordinal));

    [Fact, Trait("Lane", "unit")]
    public async Task The_agents_open_files_do_not_use_up_the_read_of_the_servers_socket()
    {
        var c = Collector();
        _sources.OpeningFiles = pid =>
        {
            if (pid != Server)
            {
                c.Base.Clock.Advance(TimeSpan.FromMilliseconds(90));   // inside its share; six of them are past the pass budget
            }
        };

        _ = await c.Pass(_budget);

        Assert.Equal(_agents.Length, WithSocket(c));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_server_socket_is_read_once_for_each_server_process()
    {
        var c = Collector();
        _ = await c.Pass(_budget);
        _ = await c.Pass(_budget);

        Assert.Equal((1, 1), (_sources.FileReads[Server], _sources.SocketReads));

        Start(ticks: 200);
        _ = await c.Pass(_budget);

        Assert.Equal((2, 2), (_sources.FileReads[Server], _sources.SocketReads));
        Assert.Equal(_agents.Length, WithSocket(c));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("unix-sockets", null)]
    [InlineData("open-files", Server)]
    public async Task A_late_read_of_a_socket_is_read_again(string source, int? pid)
    {
        var c = Collector();
        _sources.Stick(source, pid);
        var first = c.Pass(_budget);
        await _sources.Stuck.Reached(1);
        c.Base.Clock.Advance(_budget);
        _ = await first;
        _sources.Release();
        await c.Discovery.AbandonedSettled();
        Assert.Equal(0, WithSocket(c));

        _ = await c.Pass(_budget);

        Assert.Equal(_agents.Length, WithSocket(c));
    }
}
