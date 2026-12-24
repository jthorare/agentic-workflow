using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Workflows;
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

    private ValueTask<string?> Refusal(IProcessTable? processes) =>
        new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => _tmux, new FakeTerminalViewer(), new LauncherOptions(_home), new FakeTimeProvider(KnownInstants.Epoch))
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            Processes = processes,
        }).Refusal(_origin.Launch(), _origin, Token);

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

    [Fact]
    public async Task Without_a_process_table_it_refuses() => Assert.NotNull(await Refusal(processes: null));

    [Fact]
    public async Task A_closed_terminal_with_no_process_left_is_accepted() => Assert.Null(await Refusal(_processes));
}
