using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launching;

/// <summary>A step's agent keeps its settings when it comes back, by hand or by a card.</summary>
[Lane(TestLane.Unit)]
public sealed class ResumeStepSettingsTests
{
    private static readonly LaunchId _step = LaunchId.From("LCH-" + new string('0', 31) + "1");
    private static readonly LaunchId _resume = LaunchId.From("LCH-" + new string('0', 31) + "2");
    private static readonly LaunchId _again = LaunchId.From("LCH-" + new string('0', 31) + "3");
    private static readonly SessionId _session = SessionId.From("0198f2a1-0000-7000-8000-000000000001");

    private readonly LauncherRig _rig = new();

    [Theory]
    [InlineData(false)]   // 'sindri open --resume', which names no earlier launch
    [InlineData(true)]    // a card's wake, which does
    public async Task A_resumed_step_agent_is_launched_as_its_step_was(bool named)
    {
        await StepRan();

        Assert.True(await Resume(_resume, named ? _step : null));

        var asked = _rig.Launcher.Requests[^1];
        Assert.Equal([_step], _rig.Steps.Asked);
        Assert.False(asked.Attended);
        Assert.True(asked.ByPerson);
        Assert.Equal(_session, asked.Resume);
        Assert.Equal(FakeStepResumes.Worktree, asked.Worktree);
        Assert.NotNull(asked.Step?.Policy);
    }

    [Theory]
    [InlineData(false)]   // 'sindri open --resume'
    [InlineData(true)]    // a card asks for no window (the launcher's test says none opens)
    public async Task A_persons_resume_keeps_what_its_request_asks_and_is_recorded_with_their_viewer(bool card)
    {
        await StepRan();

        Assert.True(await Resume(_resume, _step, noViewer: card));

        Assert.Equal(card, _rig.Launcher.Requests[^1].NoViewer);
        var started = Assert.Single(_rig.Recorded(EventTypes.LaunchStarted).Select(_rig.Payload<LaunchStarted>), s => s.Launch == _resume);
        Assert.Equal("warp", started.Viewer.Kind);   // as for a card's own agent: the viewer this computer has, opened or not
    }

    // why: the two ways back, a person's Resume and the return for a waiting message, both take the step's kept settings; only the second keeps its time limit
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_resume_and_a_return_for_a_message_both_have_the_steps_settings(bool forMessage)
    {
        await StepRan();

        Assert.True(await Resume(_resume, _step, noViewer: forMessage, forMessage));

        Assert.Equal([_step], _rig.Steps.Asked);
        var asked = _rig.Launcher.Requests[^1];
        Assert.NotNull(asked.Step?.Policy);
        Assert.Equal((true, forMessage, forMessage), (asked.ByPerson, asked.KeepsStepTime, asked.NoViewer));
    }

    [Fact]
    public async Task A_second_resume_goes_back_to_the_steps_own_launch()
    {
        await StepRan();
        Assert.True(await Resume(_resume, _step));
        await _rig.Append(EventTypes.SessionEnded, new SessionEnded(_resume, SessionEndReason.Exit, 0), "session.ended:" + _resume.Value, A.FirstItemId);

        Assert.True(await Resume(_again, _resume));

        Assert.Equal([_step, _step], _rig.Steps.Asked);
    }

    [Fact]
    public async Task A_resumed_step_agents_launch_is_recorded_as_a_persons_with_no_step()
    {
        await StepRan();
        Assert.True(await Resume(_resume, _step));

        var started = Assert.Single(_rig.Recorded(EventTypes.LaunchStarted).Select(_rig.Payload<LaunchStarted>), s => s.Launch == _resume);

        Assert.Null(started.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_step_agent_that_cant_be_rebuilt_is_refused_with_what_to_do(bool named)
    {
        await StepRan();
        _rig.Steps.Refusal = "Run the step again.";

        Assert.False(await Resume(_resume, named ? _step : null));

        Assert.Empty(_rig.Launcher.Requests);
        Assert.Contains("Run the step again.", Assert.Single(_rig.Failures).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_persons_own_agent_resumes_as_before()
    {
        await Recorded(LaunchMode.Open, folder: null);

        Assert.True(await Resume(_resume, _step));

        Assert.Empty(_rig.Steps.Asked);
        Assert.True(Assert.Single(_rig.Launcher.Requests).Attended);
    }

    [Theory]
    [InlineData("/work/demo/.claude/worktrees/sindri-open-x", true)]
    [InlineData(null, true)]
    [InlineData("/work/demo/.claude/worktrees/wf-dev-1", false)]
    [InlineData("/work/demo/.claude/worktrees/sindri-ITM-1-2", false)]
    public async Task A_conversation_whose_opening_is_not_known_is_refused_only_when_it_points_to_a_run(string? folder, bool resumes)
    {
        await Recorded(LaunchMode.Resume, folder);

        Assert.Equal(resumes, await Resume(_resume, _step));

        Assert.Empty(_rig.Steps.Asked);
        Assert.Equal(resumes ? 0 : 1, _rig.Failures.Count);
    }

    private async Task Recorded(LaunchMode mode, string? folder)
    {
        await _rig.Boot();
        await _rig.Item();
        _ = await _rig.Tick();
        var started = new LaunchStarted(
            _step, A.FirstItemId, mode, AgentId.From("claude-code"), _session, "sindri", new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null),
            ["tmux"], CatalogSource.Builtin, "sha256:a", Instance: null, State: null)
        {
            Folder = folder,
        };
        await _rig.Append(EventTypes.LaunchStarted, started, "launch.outcome:" + _step.Value, A.FirstItemId);
        await _rig.Append(EventTypes.SessionEnded, new SessionEnded(_step, SessionEndReason.Exit, 0), "session.ended:" + _step.Value, A.FirstItemId);
    }

    private async Task StepRan()
    {
        await _rig.Boot();
        await _rig.Item();
        _ = await _rig.Tick();
        _rig.Launcher.PreChosenSession = _session;   // a resumed conversation keeps its id
        var started = new LaunchStarted(
            _step, A.FirstItemId, LaunchMode.Open, AgentId.From("claude-code"), _session, "sindri", new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null),
            ["tmux"], CatalogSource.Builtin, "sha256:a", Instance: null, State: "build")
        {
            Run = "dev@3:1",
            Node = "build",
        };
        await _rig.Append(EventTypes.LaunchStarted, started, "launch.outcome:" + _step.Value, A.FirstItemId);
        await _rig.Append(EventTypes.SessionEnded, new SessionEnded(_step, SessionEndReason.Exit, 0), "session.ended:" + _step.Value, A.FirstItemId);
    }

    private async Task<bool> Resume(LaunchId launch, LaunchId? from, bool noViewer = false, bool forMessage = false)
    {
        using var caller = _rig.Caller();
        var asked = new ItemOpenRequested(launch, A.FirstItemId, LaunchMode.Resume, AgentId.From("claude-code"), "default") { Resumes = from, NoViewer = noViewer, ForMessage = forMessage };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + launch.Value, A.FirstItemId);
        return await _rig.Launch(Assert.Single(await _rig.Tick(), p => p.Request.Launch == launch));
    }
}
