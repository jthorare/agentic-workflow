using System.Diagnostics;
using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The pane source over a control client, on a private tmux server. Heavy: it starts tmux.</summary>
[Lane(TestLane.Heavy)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class TmuxControlPaneTests : IDisposable
{
    private const string Session = "sindri-abcd1234";
    private const string Other = "sindri-efgh5678";
    private const string Persons = "#{client_control_mode} #{client_pid}";
    private readonly PrivateTmux _tmux = new();
    private readonly List<string> _warnings = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Log => Path.Combine(_tmux.Scratch, "spawns.log");

    public void Dispose() => _tmux.Dispose();

    [Fact]
    public async Task Keys_text_and_frames_go_over_the_control_client_with_no_spawn_per_key()
    {
        using var source = await Start("cat", Logging());
        await using var pane = await Open(source);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));
        await File.WriteAllTextAsync(Log, string.Empty, Token);

        const string Typed = "é✓ ;#{pid} 'a' \"b\";";
        Assert.True((await pane.SendText(Typed, Token)).IsSuccess);
        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);

        await Until(pane, f => f.Rows.Where(l => l.Contains(Typed, StringComparison.Ordinal)).Take(3).Count() == 2);
        Assert.Empty(await File.ReadAllTextAsync(Log, Token));
    }

    [Fact]
    public async Task Output_from_the_pane_wakes_the_stream_without_waiting_for_a_tick()
    {
        using var source = await Start("cat", _tmux.Options);
        await using var pane = await Open(source);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));
        var woken = TmuxTerminalPaneSource.NextOutput(pane);

        Assert.NotNull(_tmux.Run("send-keys", "-t", Session, "-l", "--", "typed elsewhere"));

        await woken.WaitAsync(TimeSpan.FromSeconds(20), TimeProvider.System, Token);
    }

    [Fact]
    public async Task A_viewed_session_has_one_client_however_many_look_and_keeps_it_ten_minutes_after_the_last()
    {
        var time = new FakeTimeProvider();
        using var source = await Start("cat", Logging(), time);
        NewSession(Other);
        NewSession("sindri-unopened");
        var first = await Open(source);
        var second = await Open(source);
        var other = await Open(source, Other);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(first));
        Assert.True(await TmuxTerminalPaneSource.ControlReady(other));
        Assert.Equal(2, Clients().Count);
        await File.WriteAllTextAsync(Log, string.Empty, Token);

        var woken = TmuxTerminalPaneSource.NextOutput(other);
        Assert.True((await other.SendText("elsewhere", Token)).IsSuccess);
        await woken.WaitAsync(TimeSpan.FromSeconds(20), TimeProvider.System, Token);
        await Until(other, f => f.Rows.Any(l => l.Contains("elsewhere", StringComparison.Ordinal)));
        Assert.Empty(await File.ReadAllTextAsync(Log, Token));

        await first.DisposeAsync();
        await second.DisposeAsync();
        await other.DisposeAsync();
        time.Advance(TimeSpan.FromMinutes(9));
        Assert.Equal(2, Clients().Count);

        time.Advance(TimeSpan.FromMinutes(2));
        await Gone(() => Clients().Count == 0);
    }

    [Fact]
    public async Task Sessions_over_the_cap_are_polled()
    {
        using var source = await Start("cat", _tmux.Options, clients: 1);
        NewSession(Other);
        await using var first = await Open(source);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(first));
        await using var over = await Open(source, Other);
        Assert.False(await TmuxTerminalPaneSource.ControlReady(over));

        Assert.True((await over.SendText("polled", Token)).IsSuccess);
        await Until(over, f => f.Rows.Any(l => l.Contains("polled", StringComparison.Ordinal)));
        _ = Assert.Single(Clients());
    }

    [Fact]
    public async Task Opening_the_view_again_and_again_runs_the_users_attach_and_detach_hooks_once_for_the_session()
    {
        using var source = await Start("cat", _tmux.Options);
        var hooks = Path.Combine(_tmux.Scratch, "hooks.log");
        foreach (var hook in (string[])["client-attached", "client-detached"])
        {
            Assert.NotNull(_tmux.Run("set-hook", "-g", hook, "run-shell 'echo " + hook + " >> " + hooks + "'"));
        }

        for (var i = 0; i < 5; i++)
        {
            await using var pane = await Open(source);
            Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));
        }

        await Gone(() => File.Exists(hooks));
        Assert.Equal(["client-attached"], await File.ReadAllLinesAsync(hooks, Token), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_lost_client_is_attached_again_after_a_pause_that_grows()
    {
        var time = new FakeTimeProvider();
        using var source = await Start("cat", _tmux.Options, time);
        await using var pane = await Open(source);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));

        await Lose();
        Assert.True((await pane.SendText("spawned", Token)).IsSuccess);
        Assert.Empty(Clients());
        time.Advance(TimeSpan.FromSeconds(1.5));
        Assert.True((await pane.SendText("again", Token)).IsSuccess);
        await Gone(() => Clients().Count == 1);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));

        await Lose();
        time.Advance(TimeSpan.FromSeconds(0.2));
        Assert.True((await pane.SendText("too soon", Token)).IsSuccess);
        Assert.Empty(Clients());
        time.Advance(TimeSpan.FromSeconds(2));
        Assert.True((await pane.SendText("later", Token)).IsSuccess);
        await Gone(() => Clients().Count == 1);
    }

    private async Task Lose()
    {
        Assert.NotNull(_tmux.Run("detach-client", "-s", "=" + Session));
        await Gone(() => Clients().Count == 0);
    }

    private void NewSession(string name) => Assert.NotNull(_tmux.Run("new-session", "-d", "-s", name, "cat"));

    [Fact]
    public async Task Sindris_client_is_not_counted_as_a_person_watching_and_a_persons_is()
    {
        using var source = await Start("cat", _tmux.Options);
        await using var pane = await Open(source);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));
        var host = new TmuxSessionHost(_tmux.Options);
        var reference = new HostRef(Core.Launch.HostKind.Tmux, Session);

        _ = Assert.Single(Clients());
        Assert.Equal(0, await host.AttachedClients(reference, Token));

        using var person = _tmux.Client(Session);
        await Gone(() => Clients().Count == 2);
        Assert.Equal(1, await host.AttachedClients(reference, Token));
        person.Kill();
    }

    [Fact]
    public async Task A_client_started_again_is_still_not_a_person()
    {
        var time = new FakeTimeProvider();
        using var source = await Start("cat", _tmux.Options, time);
        await using var pane = await Open(source);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));
        await Lose();
        time.Advance(TimeSpan.FromSeconds(2));
        Assert.True((await pane.SendText("again", Token)).IsSuccess);
        await Gone(() => Clients().Count == 1);

        Assert.Equal(0, await new TmuxSessionHost(_tmux.Options).AttachedClients(new HostRef(Core.Launch.HostKind.Tmux, Session), Token));
    }

    [Fact]
    public async Task A_session_that_tmux_would_destroy_on_detach_is_polled()
    {
        using var source = await Start("cat", _tmux.Options);
        Assert.NotNull(_tmux.Run("set-option", "-t", Session, "destroy-unattached", "keep-last"));
        await using var pane = await Open(source);

        Assert.False(await TmuxTerminalPaneSource.ControlReady(pane));
        Assert.Empty(Clients());
        Assert.True((await pane.SendText("polled", Token)).IsSuccess);
        await Until(pane, f => f.Rows.Any(l => l.Contains("polled", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_renamed_session_keeps_the_stream_of_a_pane_found_by_its_id()
    {
        using var source = await Start("cat", _tmux.Options, pane: "%0");
        await using var pane = await Open(source);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));

        Assert.NotNull(_tmux.Run("rename-session", "-t", Session, "sindri-renamed1"));
        Assert.True((await pane.SendText("after", Token)).IsSuccess);

        await Until(pane, f => f.Rows.Any(l => l.Contains("after", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("off")]
    [InlineData("on")]
    public async Task A_closed_session_ends_its_stream_and_leaves_the_others(string detachOnDestroy)
    {
        using var source = await Start("cat", _tmux.Options);
        NewSession(Other);
        Assert.NotNull(_tmux.Run("set-option", "-g", "detach-on-destroy", detachOnDestroy));
        await using var pane = await Open(source);
        await using var other = await Open(source, Other);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));

        Assert.NotNull(_tmux.Run("kill-session", "-t", "=" + Session));

        await Ends(pane);
        Assert.True((await other.SendText("still here", Token)).IsSuccess);
        await Until(other, f => f.Rows.Any(l => l.Contains("still here", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_tmux_that_ends_ends_the_stream()
    {
        using var source = await Start("cat", _tmux.Options);
        await using var pane = await Open(source);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));

        Assert.NotNull(_tmux.Run("kill-server"));

        await Ends(pane);
        Assert.True((await pane.SendKey("Enter", Token)).IsError);
    }

    [Fact]
    public async Task Stopping_Sindri_leaves_no_client_process()
    {
        var source = await Start("cat", _tmux.Options);
        await using var pane = await Open(source);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));
        var pid = int.Parse(Assert.Single(Clients()).Split(' ')[1], CultureInfo.InvariantCulture);

        source.Dispose();

        await Gone(() => !Alive(pid));
    }

    [Fact]
    public async Task A_very_fast_pane_still_ends_on_its_last_picture_for_a_slow_reader()
    {
        using var source = await Start("read go; seq 1 300000; printf 'THE END\\n'; cat", _tmux.Options);
        await using var pane = await Open(source);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));
        await using var frames = pane.Frames(Token).GetAsyncEnumerator(Token);
        Assert.True(await frames.MoveNextAsync());

        Assert.True((await pane.SendKey("Enter", Token)).IsSuccess);
        await Task.Delay(TimeSpan.FromSeconds(1), Token);   // the reader is behind while the pane floods

        while (!frames.Current.Rows.Any(static l => l.Contains("THE END", StringComparison.Ordinal)))
        {
            Assert.True(await frames.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(60), Token));
        }
    }

    [Fact]
    public async Task A_tmux_without_control_mode_is_polled_and_says_so_once()
    {
        using var source = await Start("cat", Wrapper("case \" $* \" in *' -C '*) echo 'tmux: unknown flag -f' >&2; exit 1;; esac"));
        await using var first = await Open(source);
        await using var second = await Open(source);
        Assert.False(await TmuxTerminalPaneSource.ControlReady(first));
        Assert.False(await TmuxTerminalPaneSource.ControlReady(second));

        Assert.True((await first.SendText("still works", Token)).IsSuccess);
        await Until(first, f => f.Rows.Any(l => l.Contains("still works", StringComparison.Ordinal)));
        Assert.Contains("unknown flag", Assert.Single(_warnings), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Attaching_leaves_the_sessions_environment_as_it_was()
    {
        using var source = await Start("cat", Wrapper("export SSH_AUTH_SOCK=/serve/agent DISPLAY=:serve"));
        Assert.NotNull(_tmux.Run("set-environment", "-t", Session, "SSH_AUTH_SOCK", "/mine/agent"));
        Assert.NotNull(_tmux.Run("set-environment", "-t", Session, "DISPLAY", ":mine"));

        await using var pane = await Open(source);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));

        Assert.Equal("SSH_AUTH_SOCK=/mine/agent", _tmux.Run("show-environment", "-t", Session, "SSH_AUTH_SOCK")?.Trim());
        Assert.Equal("DISPLAY=:mine", _tmux.Run("show-environment", "-t", Session, "DISPLAY")?.Trim());
    }

    [Fact]
    public async Task A_tmux_that_never_attaches_is_tried_after_pauses_that_stay_at_a_minute()
    {
        var time = new FakeTimeProvider();
        var tries = Path.Combine(_tmux.Scratch, "tries.log");
        using var source = await Start("cat", Wrapper("case \" $* \" in *' -C '*) echo try >> '" + tries + "'; exit 1;; esac"), time);
        await using var pane = await Open(source);
        Assert.False(await TmuxTerminalPaneSource.ControlReady(pane));

        foreach (var pause in (int[])[1, 2, 4, 8, 16, 32, 60])
        {
            time.Advance(TimeSpan.FromSeconds(pause));
            Assert.False(await TmuxTerminalPaneSource.ControlReady(pane));
        }

        Assert.Equal(8, (await File.ReadAllLinesAsync(tries, Token)).Length);
        time.Advance(TimeSpan.FromSeconds(30));
        Assert.False(await TmuxTerminalPaneSource.ControlReady(pane));
        Assert.Equal(8, (await File.ReadAllLinesAsync(tries, Token)).Length);
    }

    [Fact]
    public async Task At_the_cap_a_client_nobody_watches_makes_room_for_a_new_viewer()
    {
        using var source = await Start("cat", _tmux.Options, clients: 1);
        NewSession(Other);
        await using (var first = await Open(source))
        {
            Assert.True(await TmuxTerminalPaneSource.ControlReady(first));
        }

        await using var second = await Open(source, Other);

        Assert.True(await TmuxTerminalPaneSource.ControlReady(second));
        await Gone(() => Clients().Count == 1);
    }

    [Theory]
    [InlineData("100x30")]
    [InlineData("100x30", "132x40")]
    public async Task The_window_keeps_its_size_while_people_are_attached_and_Sindri_comes_and_goes(params string[] sizes)
    {
        var source = await Start("cat", _tmux.Options);
        var people = new List<Process>();
        try
        {
            foreach (var size in sizes)
            {
                people.Add(_tmux.Client(Session));
                await people[^1].StandardInput.WriteLineAsync("refresh-client -C " + size);
                await people[^1].StandardInput.FlushAsync(Token);
                await Gone(() => string.Equals(WindowSize(), size, StringComparison.Ordinal));
            }

            var before = WindowSize();
            await using var pane = await Open(source);
            Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));
            Assert.True((await pane.SendText("x", Token)).IsSuccess);
            await Until(pane, f => f.Rows.Any(l => l.Contains('x', StringComparison.Ordinal)));
            Assert.Equal(before, WindowSize());

            source.Dispose();
            await Gone(() => Clients().Count == sizes.Length);
            Assert.Equal(before, WindowSize());
        }
        finally
        {
            source.Dispose();
            foreach (var person in people)
            {
                person.Kill();
                person.Dispose();
            }
        }
    }

    [Fact]
    public async Task A_session_Sindri_did_not_start_is_let_go_a_minute_after_the_last_viewer()
    {
        var time = new FakeTimeProvider();
        using var source = await Start("cat", _tmux.Options, time, foreign: true);
        await using (var pane = await Open(source))
        {
            Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));
        }

        time.Advance(TimeSpan.FromSeconds(59));
        _ = Assert.Single(Clients());
        time.Advance(TimeSpan.FromSeconds(2));
        await Gone(() => Clients().Count == 0);
    }

    [Fact]
    public async Task A_client_that_never_finishes_attaching_is_ended()
    {
        var time = new FakeTimeProvider();
        using var source = await Start("cat", Wrapper("case \" $* \" in *' -C '*) exec sleep 600;; esac"), time);
        await using var pane = await Open(source);
        var ready = TmuxTerminalPaneSource.ControlReady(pane);

        time.Advance(TimeSpan.FromSeconds(6));

        Assert.False(await ready.WaitAsync(TimeSpan.FromSeconds(30), TimeProvider.System, Token));
    }

    [Fact]
    public async Task A_pane_nobody_types_in_that_never_stops_writing_is_read_no_faster_than_the_poll()
    {
        using var source = await Start("while :; do date +%N; done", _tmux.Options);
        await using var pane = await Open(source);
        Assert.True(await TmuxTerminalPaneSource.ControlReady(pane));
        using var window = CancellationTokenSource.CreateLinkedTokenSource(Token);
        window.CancelAfter(TimeSpan.FromSeconds(2));
        var frames = 0;

        try
        {
            await foreach (var frame in pane.Frames(window.Token))
            {
                frames++;
            }
        }
        catch (OperationCanceledException) when (!Token.IsCancellationRequested)
        {
            // the two seconds are over
        }

        Assert.InRange(frames, 2, 35);   // 66 ms apart is 30 in two seconds
    }

    private string WindowSize() => (_tmux.Run("display-message", "-p", "-t", "=" + Session + ":", "#{window_width}x#{window_height}") ?? string.Empty).Trim();

    private TmuxHostOptions Logging() => Wrapper("case \" $* \" in *' send-keys '*|*' capture-pane '*|*' display-message '*) echo \"$*\" >> '" + Log + "';; esac");

    private TmuxHostOptions Wrapper(string line)
    {
        var script = Path.Combine(_tmux.Scratch, "tmux-wrapper.sh");
        _ = ExecutableScript.Write(script, line + "\nexec tmux \"$@\"\n");
        return _tmux.Options with { Executable = script };
    }

    private async Task<TmuxTerminalPaneSource> Start(string shell, TmuxHostOptions options, TimeProvider? time = null, int clients = 32, string? pane = null, bool foreign = false)
    {
        var session = new HostSession(Session, _tmux.Scratch, ["sh", "-c", shell], new Dictionary<string, string>(StringComparer.Ordinal))
        {
            Size = new HostSize(80, 24),
        };
        Assert.True((await new TmuxSessionHost(_tmux.Options).Start(session, TimeSpan.FromSeconds(10), Token)).IsSuccess);
        return new TmuxTerminalPaneSource(options, new ByName(_tmux.Options.Socket, pane, foreign), _warnings.Add, time, clients);
    }

    private static async Task<IOpenTerminalPane> Open(TmuxTerminalPaneSource source, string session = Session) =>
        (await source.Open(new SessionRef(AgentId.From("claude-code"), SessionId.From(session)), size: null, Token)).Value;

    private List<string> Clients() => [.. (_tmux.Run("list-clients", "-F", Persons) ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries)];

    private static async Task Until(IOpenTerminalPane pane, Func<TerminalFrame, bool> found)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        await foreach (var frame in pane.Frames(limit.Token))
        {
            if (found(frame))
            {
                return;
            }
        }

        Assert.Fail("the stream ended before the frame");
    }

    private static async Task Ends(IOpenTerminalPane pane)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        await foreach (var frame in pane.Frames(limit.Token))
        {
            Assert.NotNull(frame);
        }

        Assert.False(limit.IsCancellationRequested);
    }

    private static async Task Gone(Func<bool> gone)
    {
        for (var i = 0; i < 600 && !gone(); i++)
        {
            await Task.Delay(50, Token);
        }

        Assert.True(gone());
    }

    private static bool Alive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>The session's id is the tmux session's name, and its pane unless one is given.</summary>
    private sealed class ByName(string socket, string? pane, bool foreign) : ITerminalPaneLocator
    {
        public ValueTask<Kernel.Result<TerminalTarget>> Find(SessionRef session, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Kernel.Result<TerminalTarget>>(new TerminalTarget(socket, SocketIsPath: false, session.Id.Value, pane ?? session.Id.Value, Foreign: foreign));
    }
}
