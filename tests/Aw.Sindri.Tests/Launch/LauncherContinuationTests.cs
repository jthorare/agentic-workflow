using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A continuation never starts beside the earlier agent: its terminal and its processes must be provably gone (#6198).</summary>
[Lane(TestLane.Unit)]
public sealed class LauncherContinuationTests : IDisposable
{
    private static readonly NodeRunAddress _origin = NodeRunAddress.Of(WorkflowRunId.From("triage@1:1"), NodeId.From("bugfix"));
    private readonly string _home = Directory.CreateTempSubdirectory("aw-launcher-continue-").FullName;
    private readonly FakeSessionHost _tmux = new() { AnswersPresence = true };
    private readonly FakeProcessTable _processes = new();

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ValueTask<string?> Refusal(IProcessTable? processes) => Make(processes).Refusal(_origin.Launch(), _origin, Token);

    private Launcher Make(IProcessTable? processes) =>
        new(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode, AgentEntries.Cursor]), _ => _tmux, new FakeTerminalViewer(), new LauncherOptions(_home), new FakeTimeProvider(KnownInstants.Epoch))
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            Processes = processes,
        });

    [Fact]
    public async Task A_terminal_that_is_still_there_refuses()
    {
        _ = await _tmux.Start(new HostSession(LaunchSessionName.For(_origin.Launch()), _home, ["sh"], new Dictionary<string, string>(StringComparer.Ordinal)), TimeSpan.FromSeconds(1), Token);

        Assert.Equal("the earlier session is still running", await Refusal(_processes));
    }

    [Fact]
    public async Task A_host_that_cannot_say_refuses()
    {
        _tmux.AnswersPresence = false;

        Assert.Equal("the session host can't say whether the earlier session is gone", await Refusal(_processes));
    }

    [Fact]
    public async Task A_process_left_in_the_worktree_refuses()
    {
        _ = _processes.With(new ProcessEntry(42, 1, "claude", 0, 1), cwd: "/work/repo" + RunAgentLaunches.WorktreeFor(_origin, string.Empty));

        Assert.Contains("process 42 (claude)", await Refusal(_processes), StringComparison.Ordinal);
    }

    // issue 7215: an agent whose folder can't be read may be the earlier one
    [Fact]
    public async Task An_agent_process_whose_folder_cannot_be_read_refuses()
    {
        _ = _processes.With(new ProcessEntry(43, 1, "claude", 0, 1));

        Assert.Equal("process 43 (claude) is an agent whose folder can't be read, so it may still work in the step's worktree", await Refusal(_processes));
    }

    // issue 7364: what hides a process's folder hides its program path too; the real shapes of a Cursor and a Claude Code process then
    [Theory]
    [InlineData("node", "/h/.local/bin/agent", null)]
    [InlineData("node", "/h/.local/bin/cursor-agent", null)]
    [InlineData("node", "/h/.local/bin/cursor-agent", "/h/.local/share/cursor-agent/versions/1/node")]
    [InlineData("MainThread", "agent", null)]
    [InlineData("agent", null, null)]
    [InlineData("cursor-agent", null, null)]
    [InlineData("cursor-agent", null, "/h/.local/share/cursor-agent/versions/1/node")]
    [InlineData("2.1.358", "ugrep", null)]
    [InlineData("2.1.358", "/h/.local/share/claude/versions/2.1.358", null)]
    [InlineData("node", "/h/.local/share/claude/versions/2.1.358", null)]
    public async Task An_agent_that_only_its_program_path_would_name_refuses(string comm, string? argv0, string? exe)
    {
        _ = _processes.With(new ProcessEntry(45, 1, comm, 0, 1) { Argv0 = argv0, ExePath = exe });

        Assert.Equal($"process 45 ({comm}) is an agent whose folder can't be read, so it may still work in the step's worktree", await Refusal(_processes));
    }

    [Theory]
    [InlineData("ssh-agent", "/usr/bin/ssh-agent", null)]
    [InlineData("gpg-agent", "gpg-agent", null)]
    [InlineData("node", "/usr/bin/node", null)]
    [InlineData("python3.12", "/usr/bin/python3.12", null)]
    [InlineData("agent", "/usr/local/bin/agent", "/usr/local/bin/agent")]
    public async Task A_program_that_only_looks_like_one_is_accepted(string comm, string argv0, string? exe)
    {
        _ = _processes.With(new ProcessEntry(46, 1, comm, 0, 1) { Argv0 = argv0, ExePath = exe });

        Assert.Null(await Refusal(_processes));
    }

    // why: on Linux the folders of many processes can't be read, so only an agent's counts
    [Fact]
    public async Task Another_process_whose_folder_cannot_be_read_is_accepted()
    {
        _ = _processes.With(new ProcessEntry(44, 1, "sshd", 0, 1));

        Assert.Null(await Refusal(_processes));
    }

    [Fact]
    public async Task Without_a_process_table_it_refuses() => Assert.NotNull(await Refusal(processes: null));

    // why: the rerun is accepted, waits in the queue, and by the time it starts the old terminal is there again
    [Fact]
    public async Task A_terminal_that_came_back_before_the_new_agent_starts_refuses_the_launch()
    {
        _ = await _tmux.Start(new HostSession(LaunchSessionName.For(_origin.Launch()), _home, ["sh"], new Dictionary<string, string>(StringComparer.Ordinal)), TimeSpan.FromSeconds(1), Token);
        var request = A.LaunchRequest().Build() with { Continues = _origin, EarlierSessions = [_origin.Launch()] };

        var result = await Make(_processes).Launch(request, Token);

        var failed = Assert.IsType<FailedLaunch>(result);
        Assert.Equal(SindriErrors.GraphContinueRefused.Code, failed.Error.Code);
        Assert.Contains("still running", failed.Error.Message, StringComparison.Ordinal);
        _ = Assert.Single(_tmux.Started);
    }

    [Fact]
    public async Task A_closed_terminal_with_no_process_left_is_accepted() => Assert.Null(await Refusal(_processes));
}
