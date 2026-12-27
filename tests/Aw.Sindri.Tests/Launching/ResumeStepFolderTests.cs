using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launching;

/// <summary>A wake continues a workflow step's conversation in the step's own worktree (issue 6752).</summary>
[Lane(TestLane.Unit)]
public sealed class ResumeStepFolderTests
{
    private const string Worktree = "/work/demo/.claude/worktrees/wf-dev-3-1-build";

    private static readonly LaunchId _step = LaunchId.From("LCH-" + new string('0', 31) + "1");
    private static readonly LaunchId _resume = LaunchId.From("LCH-" + new string('0', 31) + "2");
    private static readonly SessionId _session = SessionId.From("0198f2a1-0000-7000-8000-000000000001");

    private static readonly string _stepRefs = NodeRunAddress.Of(WorkflowRunId.From("dev@3:1"), NodeId.From("build"), 0).RefNamespace;

    private readonly LauncherRig _rig = new();

    // why: a run with no item gives its launches an id that no item has, so the repo can't be read from the item
    [Theory]
    [InlineData(true, null)]   // recorded before a step's launch kept its folder
    [InlineData(true, Worktree)]
    [InlineData(false, Worktree)]
    public async Task A_steps_conversation_goes_on_in_the_steps_worktree(bool hasItem, string? recorded)
    {
        await _rig.Boot();
        if (hasItem)
        {
            await _rig.Item();
        }

        _ = await _rig.Tick();
        using var caller = _rig.Caller();
        var started = new LaunchStarted(
            _step, A.FirstItemId, LaunchMode.Open, AgentId.From("claude-code"), _session, "sindri", new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null),
            ["tmux"], CatalogSource.Builtin, "sha256:a", Instance: null, State: "build")
        {
            Run = "dev@3:1",
            Node = "build",
            Folder = recorded,
        };
        await _rig.Append(EventTypes.LaunchStarted, started, "launch.outcome:" + _step.Value, A.FirstItemId);
        await _rig.Append(EventTypes.SessionEnded, new SessionEnded(_step, SessionEndReason.Exit, 0), "session.ended:" + _step.Value, A.FirstItemId);

        var asked = new ItemOpenRequested(_resume, A.FirstItemId, LaunchMode.Resume, AgentId.From("claude-code"), "default") { Resumes = _step };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + _resume.Value, A.FirstItemId);
        _ = await _rig.Launch(Assert.Single(await _rig.Tick(), p => p.Request.Launch == _resume));

        Assert.Empty(_rig.Failures.Select(static f => f.Message));
        var request = Assert.Single(_rig.Launcher.Requests);
        Assert.Equal((Worktree, "/work/demo", _session, true), (request.Worktree, request.RepoPath, request.Resume, request.Attended));
        Assert.Equal(_stepRefs, AttendedOpen.RunNamespace(request));   // where the step's branch is, so it can commit
    }

    // why: the resumed launch belongs to no step, so the second resume must find the repo in the folder the first one recorded
    [Theory]
    [InlineData(false)]   // a step's agent of a run with no item
    [InlineData(true)]    // a card's own agent in its worktree
    public async Task A_conversation_brought_back_three_times_stays_in_its_worktree(bool own)
    {
        await _rig.Boot();
        if (own)
        {
            await _rig.Item();
        }

        _rig.Launcher.OpenedFolder = Worktree;
        _rig.Launcher.PreChosenSession = _session;
        _ = await _rig.Tick();
        using var caller = _rig.Caller();
        var started = new LaunchStarted(
            _step, A.FirstItemId, LaunchMode.Open, AgentId.From("claude-code"), _session, "sindri", new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null),
            ["tmux"], CatalogSource.Builtin, "sha256:a", Instance: null, State: own ? null : "build")
        {
            Run = own ? null : "dev@3:1",
            Node = own ? null : "build",
            Folder = Worktree,
        };
        await _rig.Append(EventTypes.LaunchStarted, started, "launch.outcome:" + _step.Value, A.FirstItemId);

        var previous = _step;
        for (var time = 1; time <= 3; time++)
        {
            await _rig.Append(EventTypes.SessionEnded, new SessionEnded(previous, SessionEndReason.Exit, 0), "session.ended:" + previous.Value, A.FirstItemId);
            var next = LaunchId.From("LCH-" + new string((char)('a' + time), 32));
            var asked = new ItemOpenRequested(next, A.FirstItemId, LaunchMode.Resume, AgentId.From("claude-code"), "default") { Resumes = previous };
            await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + next.Value, A.FirstItemId);
            _ = await _rig.Launch(Assert.Single(await _rig.Tick(), p => p.Request.Launch == next));
            previous = next;
        }

        Assert.Empty(_rig.Failures.Select(static f => f.Message));
        Assert.Equal(3, _rig.Launcher.Requests.Count);
        Assert.All(_rig.Launcher.Requests, static r => Assert.Equal((Worktree, "/work/demo", _session), (r.Worktree, r.RepoPath, r.Resume)));
        Assert.All(_rig.Launcher.Requests, r => Assert.Equal(own ? AttendedOpen.RunNamespace(r.Launch) : _stepRefs, AttendedOpen.RunNamespace(r)));
    }
}
