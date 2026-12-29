using Aw.Kernel.Testing;
using Aw.Sindri.Core;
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
    private static readonly LaunchId _older = LaunchId.From("LCH-" + new string('0', 31) + "4");
    private static readonly LaunchId _elsewhere = LaunchId.From("LCH-" + new string('0', 31) + "5");
    private static readonly LaunchId _opened = LaunchId.From("LCH-" + new string('0', 31) + "6");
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

    // why: rows written before the field are read as a press of Resume, and the field is written only when set, so those rows stay as they were
    [Fact]
    public async Task A_request_written_before_the_field_reads_as_before()
    {
        await StepRan();
        Assert.True(await Resume(_resume, _step));

        var row = Assert.Single(_rig.Recorded(EventTypes.ItemOpenRequested));

        Assert.DoesNotContain("forMessage", row.Envelope.Payload, StringComparison.OrdinalIgnoreCase);
        Assert.False(_rig.Payload<ItemOpenRequested>(row).ForMessage);
    }

    // why: a session id can be on more than one row; the newest step of this card wins, and a row of another card never does
    [Fact]
    public async Task Two_launches_with_one_session_give_the_newest_steps_settings_of_that_card()
    {
        await _rig.Boot();
        await _rig.Item();
        _ = await _rig.Tick();
        _rig.Launcher.PreChosenSession = _session;
        var other = ItemId.From("ITM-" + new string('9', 32));
        await Stepped(_older, A.FirstItemId, "dev@3:1");
        await Stepped(_step, A.FirstItemId, "dev@4:1");
        await Stepped(_elsewhere, other, "dev@5:1");
        await Row(_opened, LaunchMode.Resume, folder: null);   // the conversation's newest row names no step and no earlier launch

        Assert.True(await Resume(_resume, _opened));

        Assert.Equal([_step], _rig.Steps.Asked);
    }

    // why: 'no session' would tell a card the conversation is lost, though its folder is only somewhere else than the settings now say
    [Fact]
    public async Task A_step_whose_repo_path_moved_is_refused_and_not_as_a_lost_conversation()
    {
        await _rig.Boot();
        await _rig.Item();
        _ = await _rig.Tick();
        _rig.Launcher.PreChosenSession = _session;
        await Stepped(_step, A.FirstItemId, "dev@3:1", "/old/demo/.claude/worktrees/wf-dev-1");

        Assert.False(await Resume(_resume, _step));

        var failed = Assert.Single(_rig.Failures);
        Assert.Equal(SindriErrors.LaunchRepoMissing.Code, failed.Code);
        Assert.Contains("/old/demo/", failed.Message, StringComparison.Ordinal);
        Assert.Empty(_rig.Launcher.Requests);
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
        await Row(_step, mode, folder);
    }

    private async Task Row(LaunchId launch, LaunchMode mode, string? folder)
    {
        _rig.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        var started = new LaunchStarted(
            launch, A.FirstItemId, mode, AgentId.From("claude-code"), _session, "sindri", new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null),
            ["tmux"], CatalogSource.Builtin, "sha256:a", Instance: null, State: null)
        {
            Folder = folder,
        };
        await _rig.Append(EventTypes.LaunchStarted, started, "launch.outcome:" + launch.Value, A.FirstItemId);
        await _rig.Append(EventTypes.SessionEnded, new SessionEnded(launch, SessionEndReason.Exit, 0), "session.ended:" + launch.Value, A.FirstItemId);
    }

    private async Task StepRan()
    {
        await _rig.Boot();
        await _rig.Item();
        _ = await _rig.Tick();
        _rig.Launcher.PreChosenSession = _session;   // a resumed conversation keeps its id
        await Stepped(_step, A.FirstItemId, "dev@3:1");
    }

    private async Task Stepped(LaunchId launch, ItemId item, string run, string? folder = null)
    {
        _rig.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        var started = new LaunchStarted(
            launch, item, LaunchMode.Open, AgentId.From("claude-code"), _session, "sindri", new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null),
            ["tmux"], CatalogSource.Builtin, "sha256:a", Instance: null, State: "build")
        {
            Run = run,
            Node = "build",
            Folder = folder,
        };
        await _rig.Append(EventTypes.LaunchStarted, started, "launch.outcome:" + launch.Value, item);
        await _rig.Append(EventTypes.SessionEnded, new SessionEnded(launch, SessionEndReason.Exit, 0), "session.ended:" + launch.Value, item);
    }

    private async Task<bool> Resume(LaunchId launch, LaunchId? from, bool noViewer = false, bool forMessage = false)
    {
        using var caller = _rig.Caller();
        var asked = new ItemOpenRequested(launch, A.FirstItemId, LaunchMode.Resume, AgentId.From("claude-code"), "default") { Resumes = from, NoViewer = noViewer, ForMessage = forMessage };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + launch.Value, A.FirstItemId);
        return await _rig.Launch(Assert.Single(await _rig.Tick(), p => p.Request.Launch == launch));
    }
}
