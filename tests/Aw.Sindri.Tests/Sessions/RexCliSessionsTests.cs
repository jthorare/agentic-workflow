using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sessions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The Rex CLI behind Open in Rex (boards spec D6, review R3-07): `rex ls --json` first, the top-level 'session_id' of `rex block inspect`, then the focus; a safe PATH; a flag-shaped id never runs anything.</summary>
public sealed class RexCliSessionsTests : IDisposable
{
    private readonly string _bin = Directory.CreateTempSubdirectory("aw-rex-bin").FullName;
    private readonly ScriptedRunner _runner = new();
    private readonly FakeTimeProvider _clock = new();   // a wait for Rex passes on this clock, never on the wall's

    public RexCliSessionsTests()
    {
        _runner.Clock = _clock;
        File.WriteAllText(Path.Combine(_bin, "rex"), string.Empty);
    }

    private const string AppClient = """{"clients":[{"client_id":"client:01app","info":{"kind":"app"},"connection_state":"connected"}]}""";
    private const string NoSessions = """{"sessions":[]}""";
    private const string NoClients = """{"clients":[]}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private RexCliSessions Rex(string? path = null, Action? activateApp = null) => new(_runner, name => name == "PATH" ? path ?? _bin : null, systemFolders: [], activateApp: activateApp, clock: _clock, pause: _clock.Advance);   // no system folder, so a rex installed on this box can't answer

    public void Dispose() => Directory.Delete(_bin, recursive: true);

    [Fact, Trait("Lane", "integration")]
    public async Task It_probes_the_server_then_reads_the_top_level_session_id_then_focuses_with_the_validated_ids_after_fixed_flags()
    {
        _runner.Answers = [NoSessions, """{ "session_id": "sess-9", "block": { "session_id": "nested" } }""", string.Empty, AppClient, string.Empty];

        var result = await Rex().Focus("blk_1", Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal("sess-9", result.Value);
        Assert.Equal(
            [
                "--autostart=false --timeout 3s ls --json",
                "--autostart=false --timeout 3s block inspect blk_1 --json",
                "--autostart=false --timeout 3s focus -s sess-9 blk_1",
                "--autostart=false --timeout 3s client ls -s sess-9 --json",
                "--autostart=false --timeout 3s -C client:01app do session.select session_id=sess-9",
            ],
            _runner.Calls.Select(static c => string.Join(' ', c.Arguments)),
            StringComparer.Ordinal);
        Assert.All(_runner.Calls, c => Assert.Equal(Path.Combine(_bin, "rex"), c.File));   // run by full path, never looked up again by name
    }

    [Fact, Trait("Lane", "integration")]
    public async Task Headless_focus_resolves_session_via_block_ls_all_and_selects_it_on_the_app_client_that_has_it_attached()
    {
        var listing = string.Join('\n', [
            "SESSION                     WINDOW  ID                                          FLAVOR                           LABEL  PLACEMENT  OWNER",
            "frn-8938-dup-nights         1       block:01a28a5d-7139-7bb8-aecb-8a98c28e06e5  com.superlogical.terminal.shell  shell  placed     client:01a285c5-6fe2-70a7-afa5-5bdacce4a9c2",
        ]);
        var inspectJson = """{"session_id":"session:01a28a5d-7139-79b4-aa99-b2ae335b5d8c","block":{"block_id":"block:01a28a5d-7139-7bb8-aecb-8a98c28e06e5","flavor":"com.superlogical.terminal.shell","placement":"placed","window_id":"window:01a28a5d-7172-7586-b06e-c297a1d576d3","owner":"client:01a285c5-6fe2-70a7-afa5-5bdacce4a9c2"}}""";
        _runner.Answers = [NoSessions, null, listing, inspectJson, string.Empty, AppClient, string.Empty];

        var result = await Rex().Focus("block:01a28a5d-7139-7bb8-aecb-8a98c28e06e5", Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal("session:01a28a5d-7139-79b4-aa99-b2ae335b5d8c", result.Value);
        Assert.Equal(
            [
                "--autostart=false --timeout 3s ls --json",
                "--autostart=false --timeout 3s block inspect block:01a28a5d-7139-7bb8-aecb-8a98c28e06e5 --json",
                "--autostart=false --timeout 3s block ls -A --short=false",
                "--autostart=false --timeout 3s block inspect -s frn-8938-dup-nights block:01a28a5d-7139-7bb8-aecb-8a98c28e06e5 --json",
                "--autostart=false --timeout 3s focus -s session:01a28a5d-7139-79b4-aa99-b2ae335b5d8c block:01a28a5d-7139-7bb8-aecb-8a98c28e06e5",
                "--autostart=false --timeout 3s client ls -s session:01a28a5d-7139-79b4-aa99-b2ae335b5d8c --json",
                "--autostart=false --timeout 3s -C client:01app do session.select session_id=session:01a28a5d-7139-79b4-aa99-b2ae335b5d8c window_id=window:01a28a5d-7172-7586-b06e-c297a1d576d3",
            ],
            _runner.Calls.Select(static c => string.Join(' ', c.Arguments)),
            StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_session_id_that_is_only_nested_is_not_taken_and_nothing_is_focused()
    {
        _runner.Answers = [NoSessions, """{ "block": { "session_id": "nested" } }"""];

        var result = await Rex().Focus("blk_1", Token);

        Assert.Equal("SND-BOARD-005", result.Error.Code);
        Assert.Equal(2, _runner.Calls.Count);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("-S")]
    [InlineData("-C")]
    [InlineData("-e")]
    [InlineData("a..b")]
    public async Task A_flag_or_a_dotdot_id_never_starts_rex(string block)
    {
        var result = await Rex().Focus(block, Token);

        Assert.Equal("SND-BOARD-005", result.Error.Code);
        Assert.Empty(_runner.Calls);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task No_rex_on_the_path_is_snd_board_005_and_runs_nothing()
    {
        var result = await Rex(path: "/nonexistent-aw-rex-dir").Focus("blk_1", Token);

        Assert.Equal("SND-BOARD-005", result.Error.Code);
        Assert.Empty(_runner.Calls);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_failing_server_probe_stops_before_inspect()
    {
        _runner.Fail = true;

        var result = await Rex().Focus("blk_1", Token);

        Assert.Equal("SND-BOARD-005", result.Error.Code);
        _ = Assert.Single(_runner.Calls);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task The_child_gets_the_safe_path_only()
    {
        _runner.Answers = [NoSessions, """{ "session_id": "sess-9" }""", string.Empty, AppClient, string.Empty];

        _ = await Rex(path: $"relative/bin:{_bin}").Focus("blk_1", Token);

        var childPath = _runner.Calls[0].Options!.Environment!["PATH"]!;
        Assert.Equal(_bin, childPath);   // the relative entry is gone and this fixture passes no system folder
    }

    [Fact, Trait("Lane", "unit")]
    public void The_safe_path_drops_relative_empty_dotdot_and_duplicate_entries_and_ends_with_the_system_folders()
    {
        var safe = RexCliSessions.SafePath("bin::.:/abs/ok:/abs/../etc:/abs/ok:/usr/bin");

        Assert.Equal(["/abs/ok", "/usr/bin", "/usr/local/bin", "/opt/homebrew/bin", "/bin"], safe);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task OpenTmux_creates_a_new_rex_session_attached_to_tmux_and_selects_it_on_the_app_client()
    {
        var created = """{"session_id":"session:01new","initial_windows":[{"window_id":"window:01w","block_ids":["block:01b"]}]}""";
        var clients = """{"clients":[{"client_id":"client:01cli","info":{"kind":"cli"},"connection_state":"connected"},{"client_id":"client:01app","info":{"kind":"app"},"connection_state":"connected"}]}""";
        _runner.Answers = [NoSessions, created, string.Empty, NoClients, clients, string.Empty, string.Empty];
        var raised = 0;

        var result = await Rex(activateApp: () => raised++).OpenTmux("snd-LCH-1", "sindri-launch", socketIsPath: false, "snd-LCH-1", Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(("block:01b", "session:01new"), (result.Value.Block, result.Value.Session));
        Assert.Equal(1, raised);
        Assert.Equal(
            [
                "--autostart=false --timeout 3s ls --json",
                "--autostart=false --timeout 3s new snd-LCH-1 --json -- tmux -L sindri-launch attach -t =snd-LCH-1",
                "--autostart=false --timeout 3s focus -s session:01new block:01b",
                "--autostart=false --timeout 3s client ls -s session:01new --json",
                "--autostart=false --timeout 3s client ls --json",
                "--autostart=false --timeout 3s -C client:01app do client.window.new",
                "--autostart=false --timeout 3s -C client:01app do session.select session_id=session:01new window_id=window:01w",
            ],
            _runner.Calls.Select(static c => string.Join(' ', c.Arguments)),
            StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task OpenTmux_reuses_an_existing_rex_session_with_a_placed_block()
    {
        var sessions = """{"sessions":[{"session_id":"session:01old","label":"snd-LCH-1"}]}""";
        var blocks = """{"blocks":[{"block_id":"block:01old","placement":"placed","window_id":"window:01old"}]}""";
        var clients = """{"clients":[{"client_id":"client:01app","info":{"kind":"app"},"connection_state":"connected"}]}""";
        _runner.Answers = [sessions, blocks, string.Empty, NoClients, clients, string.Empty, string.Empty];

        var result = await Rex().OpenTmux("snd-LCH-1", "/tmp/tmux-501/default", socketIsPath: true, "snd-LCH-1", Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(("block:01old", "session:01old"), (result.Value.Block, result.Value.Session));
        Assert.DoesNotContain(_runner.Calls, c => c.Arguments.Contains("new", StringComparer.Ordinal));
        Assert.Contains(_runner.Calls, c => string.Join(' ', c.Arguments) == "--autostart=false --timeout 3s -C client:01app do client.window.new");
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("-S", "sindri-launch", false, "snd-1")]
    [InlineData("snd-1", "-S", false, "snd-1")]
    [InlineData("snd-1", "/tmp/../etc", true, "snd-1")]
    [InlineData("snd-1", "sindri-launch", false, "-t")]
    public async Task OpenTmux_refuses_unsafe_ids_or_socket_paths_before_starting_rex(string label, string socket, bool isPath, string tmuxSession)
    {
        var result = await Rex().OpenTmux(label, socket, isPath, tmuxSession, Token);

        Assert.Equal("SND-BOARD-005", result.Error.Code);
        Assert.Empty(_runner.Calls);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("!Error: the person said no (status=403 code=refused)", "Rex answered: Error: the person said no", "look at Rex, then press Open in Rex again")]
    [InlineData("!Error: remote control is off (status=403 code=refused)", "remote control is off", "Settings > General > Client Info")]
    [InlineData("!Error: the app could not do it\n(status=501 code=not_supported)", "does not offer that action", "update Rex")]
    [InlineData("!Error: no such action (code=not_supported)", "does not offer that action", "update Rex")]
    [InlineData("!Error: reconnecting (code=client_unavailable)", "busy or had just disconnected", "press Open in Rex again")]
    [InlineData("!timeout", "did not answer in time", "look at Rex before you press again")]
    public async Task A_failed_app_action_says_what_rex_answered_with_one_fix(string answer, string why, string fix)
    {
        _runner.Answers = [NoSessions, """{ "session_id": "sess-9" }""", string.Empty, AppClient, answer];

        var result = await Rex().Focus("blk_1", Token);

        Assert.Equal("SND-BOARD-005", result.Error.Code);
        Assert.Contains(why, result.Error.Message, StringComparison.Ordinal);
        Assert.Contains(fix, result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(2, result.Error.Message.Split("(fix:", StringSplitOptions.None).Length);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_session_no_window_shows_gets_a_new_window_once_and_a_failed_one_is_not_retried()
    {
        _runner.Answers = [NoSessions, """{ "session_id": "sess-9" }""", string.Empty, NoClients, AppClient, "!timeout"];

        var result = await Rex().Focus("blk_1", Token);

        Assert.Contains("did not answer in time", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal("--autostart=false --timeout 3s -C client:01app do client.window.new", string.Join(' ', _runner.Calls[^1].Arguments));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_quit_rex_is_opened_even_when_the_cli_can_print_its_version()
    {
        _runner.Answers = [null, NoSessions, """{ "session_id": "sess-9" }""", string.Empty, AppClient, string.Empty];
        var raised = 0;

        var result = await Rex(activateApp: () => raised++).Focus("blk_1", Token);

        Assert.True(result.IsSuccess, result.IsError ? result.Error.ToString() : null);
        Assert.Equal(2, raised);
        Assert.All(_runner.Calls.Take(2), call => Assert.Equal("--autostart=false --timeout 3s ls --json", string.Join(' ', call.Arguments)));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task With_no_rex_window_at_all_the_focus_is_an_error_that_says_to_open_rex()
    {
        _runner.Answers = [NoSessions, """{ "session_id": "sess-9" }""", string.Empty, .. Enumerable.Repeat(NoClients, 40)];

        var result = await Rex().Focus("blk_1", Token);

        Assert.Equal("SND-BOARD-005", result.Error.Code);
        Assert.Contains("no Rex window", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_press_stops_waiting_for_a_hanging_rex_after_fifteen_seconds()
    {
        _runner.Hang = true;
        var started = _clock.GetTimestamp();

        var result = await Rex(activateApp: () => { }).Focus("blk_1", Token);

        Assert.True(result.IsError);
        Assert.InRange(_clock.GetElapsedTime(started), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(15));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_press_stops_waiting_for_an_app_that_never_connects_after_fifteen_seconds()
    {
        _runner.Answers = [NoSessions, """{ "session_id": "sess-9" }""", string.Empty, .. Enumerable.Repeat(NoClients, 200)];
        var started = _clock.GetTimestamp();

        var result = await Rex(activateApp: () => { }).Focus("blk_1", Token);

        Assert.Contains("no Rex window is connected", result.Error.Message, StringComparison.Ordinal);
        Assert.InRange(_clock.GetElapsedTime(started), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(15));
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_key_in_rexs_answer_is_not_shown()
    {
        var key = "ghp_" + new string('a', 36);
        _runner.Answers = [NoSessions, """{ "session_id": "sess-9" }""", string.Empty, AppClient, "!Error: bad header " + key];

        var result = await Rex().Focus("blk_1", Token);

        Assert.DoesNotContain(key, result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("Rex answered: Error: bad header", result.Error.Message, StringComparison.Ordinal);
    }

    private sealed class ScriptedRunner : IToolRunner
    {
        private int _next;

        public string?[] Answers { get; set; } = [];

        public bool Fail { get; set; }

        public FakeTimeProvider? Clock { get; set; }

        /// <summary>Every call hangs until it is killed at the limit it was given.</summary>
        public bool Hang { get; set; }

        public List<(string File, IReadOnlyList<string> Arguments, ToolRunOptions? Options)> Calls { get; } = [];

        public ToolRun Run(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, ToolRunOptions? options = null, CancellationToken cancellationToken = default)
        {
            Calls.Add((fileName, arguments, options));
            if (string.Equals(arguments[^1], "version", StringComparison.Ordinal))
            {
                return new ToolRun(ToolOutcome.Exited, ExitCode: 0, Output: "rex 1.0.2");
            }

            if (Hang)
            {
                Clock?.Advance(timeout);
                return ToolRun.TimedOut;
            }

            if (Fail || _next >= Answers.Length)
            {
                return new ToolRun(ToolOutcome.Exited, ExitCode: 1, Output: string.Empty);
            }

            var next = Answers[_next++];
            if (next is ['!', .. var said])
            {
                return said == "timeout" ? ToolRun.TimedOut : new ToolRun(ToolOutcome.Exited, ExitCode: 1, Output: string.Empty, Error: said);
            }

            return next is null
                ? new ToolRun(ToolOutcome.Exited, ExitCode: 3, Output: string.Empty)
                : new ToolRun(ToolOutcome.Exited, ExitCode: 0, Output: next);
        }
    }
}
