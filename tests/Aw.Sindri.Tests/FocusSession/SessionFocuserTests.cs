using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.ListSessions;
using Aw.Sindri.Tests.Sessions;
using LaunchTerminalFacts = Aw.Sindri.Core.Launch.TerminalFacts;
using SessionTerminalFacts = Aw.Sindri.Core.Sessions.TerminalFacts;

namespace Aw.Sindri.Tests.FocusSession;

/// <summary>SessionFocuser (collector spec §6.2, CO-4a; #3023): Rex, detached tmux viewer, Warp/kitty/wezterm direct focus with stripped TMUX env, and copy fallback.</summary>
public sealed class SessionFocuserTests
{
    private readonly StubRunner _runner = new();
    private readonly FakeProcessTable _table = new();
    private readonly StubViewer _viewer = new();
    private readonly StubRex _rex = new();

    private SessionFocuser Focuser() => new(_runner, _table, _viewer, _rex);

    [Fact, Trait("Lane", "unit")]
    public async Task Focus_uses_Rex_first_when_a_valid_rex_block_is_present()
    {
        var session = SessionsRig.Claude() with { Host = SessionsRig.Claude().Host with { RexBlock = "blk_01" } };

        var outcome = await Focuser().Focus(session, SessionsRig.Token);

        Assert.Equal(("focused", "rex"), (outcome.Outcome, outcome.Method));
        Assert.Equal(["blk_01"], _rex.Blocks);
        Assert.Empty(_runner.Calls);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Focus_opens_configured_viewer_for_a_detached_tmux_session()
    {
        var claude = SessionsRig.Claude();
        var detached = claude with { Host = claude.Host with { Tmux = claude.Host.Tmux! with { AttachedClients = 0 } } };

        var outcome = await Focuser().Focus(detached, SessionsRig.Token);

        Assert.Equal(("opened-viewer", "viewer"), (outcome.Outcome, outcome.Method));
        var opened = Assert.Single(_viewer.Requests);
        Assert.Equal(["tmux", "-S", "/tmp/tmux-1000/default", "attach", "-t", "=main"], opened.AttachArgv);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Focus_uses_warp_focus_url_and_strips_tmux_env_while_keeping_display()
    {
        var claude = SessionsRig.Claude();
        _ = _table.With(SessionData.Proc(99, parent: 1, "warp"), new Dictionary<string, string>(StringComparer.Ordinal) { ["DISPLAY"] = ":0", ["TMUX"] = "/tmp/tmux,1,0" });

        var outcome = await Focuser().Focus(claude, SessionsRig.Token);

        Assert.Equal(("focused", "warp"), (outcome.Outcome, outcome.Method));
        var call = Assert.Single(_runner.Calls);
        Assert.Equal([claude.Host.Terminal!.WarpFocusUrl!], call.Argv);
        Assert.Equal(":0", call.Options!.Environment!["DISPLAY"]);
        Assert.Null(call.Options.Environment["TMUX"]);
        Assert.Null(call.Options.Environment["TMUX_PANE"]);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Focus_raises_kitty_and_wezterm_panes_directly()
    {
        var kitty = SessionsRig.Codex() with { Host = new HostInfo("kitty", "kitty") { Terminal = new SessionTerminalFacts("kitty", 50) { KittyWindow = "7", KittyListenOn = "unix:/tmp/kitty-1" } } };
        var wezterm = SessionsRig.Codex() with { Host = new HostInfo("wezterm", "WezTerm") { Terminal = new SessionTerminalFacts("wezterm", 51) { WeztermPane = "3" } } };

        var k = await Focuser().Focus(kitty, SessionsRig.Token);
        var w = await Focuser().Focus(wezterm, SessionsRig.Token);

        Assert.Equal(("focused", "kitty", "focused", "wezterm"), (k.Outcome, k.Method, w.Outcome, w.Method));
        Assert.Equal(["@", "--to", "unix:/tmp/kitty-1", "focus-window", "--match", "id:7"], _runner.Calls[0].Argv);
        Assert.Equal(["cli", "activate-pane", "--pane-id", "3"], _runner.Calls[1].Argv);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Focus_falls_back_to_copy_when_no_terminal_or_tool_succeeds()
    {
        _runner.Next = ToolRun.Missing;
        var outcome = await Focuser().Focus(SessionsRig.Claude(), SessionsRig.Token);

        Assert.Equal(("copy", "none"), (outcome.Outcome, outcome.Method));
        Assert.Equal(["tmux", "-S", "/tmp/tmux-1000/default", "attach", "-t", "=main"], outcome.Copy);
    }

    private sealed class StubRunner : IToolRunner
    {
        public List<(string File, IReadOnlyList<string> Argv, ToolRunOptions? Options)> Calls { get; } = [];
        public ToolRun Next { get; set; } = new(ToolOutcome.Exited, 0, string.Empty);

        public ToolRun Run(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, ToolRunOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls.Add((fileName, arguments, options));
            return Next;
        }
    }

    private sealed class StubViewer : ITerminalViewer
    {
        public string Kind => "warp";
        public List<ViewerRequest> Requests { get; } = [];

        public ValueTask<ViewerOutcome> Open(ViewerRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return ValueTask.FromResult(ViewerOutcome.Opened with { ViewerLabel = "Warp" });
        }

        public ValueTask<LaunchTerminalFacts> Probe(CancellationToken cancellationToken) => ValueTask.FromResult(new LaunchTerminalFacts("warp", "Warp", Present: true, "test", ConfigPath: null, Problem: null, Detail: null));
    }

    private sealed class StubRex : IRexSessions
    {
        public List<string> Blocks { get; } = [];

        public ValueTask<Result<string>> Focus(string block, CancellationToken cancellationToken)
        {
            Blocks.Add(block);
            return ValueTask.FromResult<Result<string>>("rex-sess-1");
        }

        public ValueTask<Result<RexOpenedBlock>> OpenTmux(string label, string socket, bool socketIsPath, string tmuxSession, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<RexOpenedBlock>>(KernelErrors.Unavailable.With("unused"));
    }
}
