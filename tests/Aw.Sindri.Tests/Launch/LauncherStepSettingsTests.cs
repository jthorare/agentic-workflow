using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Execution;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A step's agent a person brings back starts with the step's settings, at a terminal the person can type in.</summary>
[Lane(TestLane.Integration)]
public sealed class LauncherStepSettingsTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly FakeSessionHost _host = new();
    private readonly FakeTerminalViewer _viewer = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_step_agent_brought_back_by_a_person_has_its_rules_no_first_line_and_stays_open()
    {
        var policy = new StepPolicy(["Bash(git status:*)"], StepPermissionMode.Default, WritablePath: null) { DeniedTools = ["AskUserQuestion"], ResumeHook = true };
        var session = SessionId.From("5e55e55e-0000-4000-8000-000000000001");
        var request = A.LaunchRequest().InDirectory(_home.Path).InWorktree(_home.Path).Unattended(new StepArgs("opus", policy, new StepRef("build", "run_agent"))).Resuming(session).Build() with { ByPerson = true };

        var started = Assert.IsType<StartedLaunch>(await Launcher().Launch(request, Token));

        var argv = Assert.Single(_host.Started).Argv.ToList();
        Assert.Equal(_home.Path, started.Folder);
        Assert.Contains("opus", argv, StringComparer.Ordinal);
        Assert.DoesNotContain("-p", argv, StringComparer.Ordinal);
        Assert.DoesNotContain("--print", argv, StringComparer.Ordinal);
        Assert.DoesNotContain(argv, static a => a.Contains("run_agent", StringComparison.Ordinal));
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(argv[argv.IndexOf("--settings") + 1], Token));
        var permissions = document.RootElement.GetProperty("permissions");
        Assert.Contains("AskUserQuestion", permissions.GetProperty("deny").EnumerateArray().Select(static e => e.GetString()), StringComparer.Ordinal);
        Assert.Contains("Bash(git status:*)", permissions.GetProperty("allow").EnumerateArray().Select(static e => e.GetString()), StringComparer.Ordinal);
        Assert.Equal("resume", document.RootElement.GetProperty("hooks").GetProperty("SessionStart")[0].GetProperty("matcher").GetString());
        var onAnyStart = document.RootElement.GetProperty("hooks").GetProperty("SessionStart").EnumerateArray().Where(static g => !g.TryGetProperty("matcher", out _)).ToList();
        Assert.Contains(".started", Assert.Single(onAnyStart).GetProperty("hooks")[0].GetProperty("command").GetString(), StringComparison.Ordinal);   // a message waits until it ran
    }

    [Theory]
    [InlineData(HostKind.Tmux, false, 1)]
    [InlineData(HostKind.None, false, 1)]   // a host that starts nothing: the window is where the agent runs
    [InlineData(HostKind.Tmux, true, 0)]    // a card shows the terminal itself
    public async Task A_person_gets_a_window_unless_their_card_shows_the_terminal(HostKind host, bool card, int windows)
    {
        _host.Kind = host;
        var theirs = new FakeSessionHost { Kind = HostKind.None };   // whatever host the person configured
        var request = ByHand(_home.Path) with { NoViewer = card };

        var started = Assert.IsType<StartedLaunch>(await Launcher(theirs: theirs).Launch(request, Token));

        Assert.Empty(theirs.Started);   // it would not be given the step's arguments and environment
        Assert.Equal(windows, _viewer.Requests.Count);
        Assert.Equal(host == HostKind.Tmux ? 1 : 0, _host.Started.Count);
        Assert.Equal(windows == 0 ? ViewerOutcomeKind.Skipped : ViewerOutcomeKind.Opened, started.Viewer.Kind);
    }

    [Fact]
    public async Task A_step_agent_nobody_brought_back_by_hand_gets_no_window_and_the_steps_host()
    {
        var theirs = new FakeSessionHost { Kind = HostKind.None };

        _ = Assert.IsType<StartedLaunch>(await Launcher(theirs: theirs).Launch(ByHand(_home.Path) with { ByPerson = false }, Token));

        _ = Assert.Single(_host.Started);
        Assert.Empty(theirs.Started);
        Assert.Empty(_viewer.Requests);
    }

    [Fact]
    public async Task A_person_is_told_why_when_tmux_cant_start_the_steps_agent()
    {
        var missing = new TmuxSessionHost(new TmuxHostOptions(Path.Combine(_home.Path, "no-tmux")));

        var failed = Assert.IsType<FailedLaunch>(await Launcher(steps: missing).Launch(ByHand(_home.Path), Token));

        Assert.Equal(SindriErrors.LaunchTimedOut.Code, failed.Error.Code);
        Assert.Contains("tmux", failed.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_viewer.Requests);
    }

    [Fact]
    public async Task A_step_agent_whose_folder_is_gone_is_not_started()
    {
        var failed = Assert.IsType<FailedLaunch>(await Launcher().Launch(ByHand(Path.Combine(_home.Path, "gone")), Token));

        Assert.Equal(SindriErrors.LaunchNoSession.Code, failed.Error.Code);
        Assert.Empty(_host.Started);
    }

    [Fact]
    public async Task A_person_never_waits_for_memory()
    {
        var request = ByHand(_home.Path);
        var full = Launcher(static (_, _) => ValueTask.FromResult<Error?>(SindriErrors.LaunchSessionWait.With("no memory")));

        _ = Assert.IsType<StartedLaunch>(await full.Launch(request, Token));
    }

    private LaunchRequest ByHand(string folder) =>
        A.LaunchRequest().InDirectory(_home.Path).InWorktree(folder).Unattended(new StepArgs(Model: null, Policy: null, new StepRef("build", "run_agent"))).Resuming(SessionId.From("5e55e55e-0000-4000-8000-000000000001")).Build() with { ByPerson = true };

    private Launcher Launcher(Func<LaunchId, CancellationToken, ValueTask<Error?>>? memory = null, FakeSessionHost? theirs = null, ISessionHost? steps = null)
    {
        var options = new LauncherOptions(_home.Path) { SindriHome = _home.Path };
        return new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), attended => attended ? theirs ?? _host : steps ?? _host, _viewer, options, new FakeTimeProvider(KnownInstants.Epoch))
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            MemoryWait = memory ?? (static (_, _) => ValueTask.FromResult<Error?>(null)),
        });
    }
}
