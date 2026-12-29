using System.Text;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launching;

/// <summary>An open carries its chosen model into the launch request and onto launch.started, and a resume keeps the recorded model (issue 5696).</summary>
[Lane(TestLane.Unit)]
public sealed class LaunchPlansModelTests
{
    private const string Tree = "/work/demo/.claude/worktrees/sindri-open-old";

    private static readonly LaunchId _first = LaunchId.From("LCH-" + new string('0', 31) + "1");
    private static readonly LaunchId _second = LaunchId.From("LCH-" + new string('0', 31) + "2");
    private static readonly BoardCardId _card = BoardCardId.From("crd-1");
    private static readonly SessionId _session = SessionId.From("0198f2a1-0000-7000-8000-000000000001");

    private readonly LauncherRig _rig = new();

    [Fact]
    public void Item_open_requested_omits_model_when_null_and_round_trips_when_set()
    {
        const string plain = """{"launchId":"LCH-00000000000000000000000000000001","item":"ITM-00000000000000000000000000000001","mode":"open","target":"codex","chosenBy":"click"}""";

        var without = AwJson.Deserialize<ItemOpenRequested>(Encoding.UTF8.GetBytes(plain), SliceHarness.Json).Value;
        var with = without with { Model = "gpt-5.4" };
        var roundTripped = AwJson.Deserialize<ItemOpenRequested>(AwJson.Serialize(with, SliceHarness.Json), SliceHarness.Json).Value;

        Assert.Null(without.Model);
        Assert.Equal(plain, Encoding.UTF8.GetString(AwJson.Serialize(without, SliceHarness.Json)));
        Assert.Equal("gpt-5.4", roundTripped.Model);
    }

    [Fact]
    public async Task An_open_copies_its_model_into_the_launch_request_and_launch_started()
    {
        await Boot();
        using var caller = _rig.Caller();
        var asked = new ItemOpenRequested(_first, A.FirstItemId, LaunchMode.Open, AgentId.From("claude-code"), "click") { Card = _card, CardKnown = true, Model = "opus" };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + _first.Value, A.FirstItemId);

        Assert.True(await _rig.Launch(Assert.Single(await _rig.Tick(), static p => p.Request.Launch == _first)));

        Assert.Equal("opus", Assert.Single(_rig.Launcher.Requests).Model);
        var started = Assert.Single(_rig.Recorded(EventTypes.LaunchStarted).Select(_rig.Payload<LaunchStarted>), static s => s.Launch == _first);
        Assert.Equal("opus", started.Model);
    }

    [Fact]
    public async Task A_takeover_copies_its_model_into_the_launch_request()
    {
        await Boot();
        await Ended(_first, model: "sonnet");
        using var caller = _rig.Caller();
        var asked = new ItemOpenRequested(_second, A.FirstItemId, LaunchMode.Open, AgentId.From("codex"), "click") { Card = _card, CardKnown = true, TakesOverFrom = _first, Model = "gpt-5.4" };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + _second.Value, A.FirstItemId);

        Assert.True(await _rig.Launch(Assert.Single(await _rig.Tick(), static p => p.Request.Launch == _second)));

        var request = Assert.Single(_rig.Launcher.Requests);
        Assert.Equal(("gpt-5.4", Tree), (request.Model, request.Worktree));
    }

    [Theory]
    [InlineData("opus")]
    [InlineData(null)]
    public async Task A_resume_with_no_model_keeps_the_ended_launch_model(string? recorded)
    {
        await Boot();
        await Ended(_first, model: recorded);
        using var caller = _rig.Caller();
        var asked = new ItemOpenRequested(_second, A.FirstItemId, LaunchMode.Resume, AgentId.From("claude-code"), "default") { Card = _card, CardKnown = true, Resumes = _first };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + _second.Value, A.FirstItemId);

        Assert.True(await _rig.Launch(Assert.Single(await _rig.Tick(), static p => p.Request.Launch == _second)));

        Assert.Equal(recorded, Assert.Single(_rig.Launcher.Requests).Model);
        var started = Assert.Single(_rig.Recorded(EventTypes.LaunchStarted).Select(_rig.Payload<LaunchStarted>), static s => s.Launch == _second);
        Assert.Equal(recorded, started.Model);
    }

    [Fact]
    public async Task A_resume_with_an_explicit_model_uses_the_requests_model_over_the_ended_one()
    {
        await Boot();
        await Ended(_first, model: "sonnet");
        using var caller = _rig.Caller();
        var asked = new ItemOpenRequested(_second, A.FirstItemId, LaunchMode.Resume, AgentId.From("claude-code"), "click") { Card = _card, CardKnown = true, Resumes = _first, Model = "opus" };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + _second.Value, A.FirstItemId);

        Assert.True(await _rig.Launch(Assert.Single(await _rig.Tick(), static p => p.Request.Launch == _second)));

        Assert.Equal("opus", Assert.Single(_rig.Launcher.Requests).Model);
    }

    [Fact]
    public async Task A_resumed_step_keeps_the_steps_own_model()
    {
        await Boot();
        _rig.Launcher.PreChosenSession = _session;
        var stepStarted = new LaunchStarted(
            _first, A.FirstItemId, LaunchMode.Open, AgentId.From("claude-code"), _session, "sindri",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null),
            ["tmux"], CatalogSource.Builtin, "sha256:a", Instance: null, State: "build", Attempt: null, Sandbox: null, Model: "opus")
        {
            Run = "dev@3:1",
            Node = "build",
            Folder = FakeStepResumes.Worktree,
        };
        await _rig.Append(EventTypes.LaunchStarted, stepStarted, "launch.outcome:" + _first.Value, A.FirstItemId);
        await _rig.Append(EventTypes.SessionEnded, new SessionEnded(_first, SessionEndReason.Exit, 0), "session.ended:" + _first.Value, A.FirstItemId);
        using var caller = _rig.Caller();
        var asked = new ItemOpenRequested(_second, A.FirstItemId, LaunchMode.Resume, AgentId.From("claude-code"), "default") { Resumes = _first };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + _second.Value, A.FirstItemId);

        Assert.True(await _rig.Launch(Assert.Single(await _rig.Tick(), static p => p.Request.Launch == _second)));

        var request = Assert.Single(_rig.Launcher.Requests);
        Assert.Equal("opus", request.Step?.Model);
        Assert.Null(request.Model);
        var started = Assert.Single(_rig.Recorded(EventTypes.LaunchStarted).Select(_rig.Payload<LaunchStarted>), static s => s.Launch == _second);
        Assert.Equal("opus", started.Model);
    }

    private async Task Boot()
    {
        await _rig.Boot();
        await _rig.Item();
        _ = await _rig.Tick();
    }

    private async Task Ended(LaunchId launch, string? model, string? effort = null)
    {
        using var caller = _rig.Caller();
        var asked = new ItemOpenRequested(launch, A.FirstItemId, LaunchMode.Open, AgentId.From("claude-code"), "default") { Card = _card, CardKnown = true, Model = model, Effort = effort };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + launch.Value, A.FirstItemId);
        var started = new LaunchStarted(
            launch, A.FirstItemId, LaunchMode.Open, AgentId.From("claude-code"), _session, "sindri",
            new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null),
            ["tmux"], CatalogSource.Builtin, "sha256:a", Instance: null, State: null, Attempt: null, Sandbox: null, Model: model)
        {
            Folder = Tree,
            Effort = effort,
        };
        await _rig.Append(EventTypes.LaunchStarted, started, "launch.outcome:" + launch.Value, A.FirstItemId);
        await _rig.Append(EventTypes.SessionEnded, new SessionEnded(launch, SessionEndReason.Exit, 0), "session.ended:" + launch.Value, A.FirstItemId);
    }

    [Fact]
    public void Item_open_requested_omits_effort_when_null_and_round_trips_when_set()
    {
        const string plain = """{"launchId":"LCH-00000000000000000000000000000001","item":"ITM-00000000000000000000000000000001","mode":"open","target":"codex","chosenBy":"click"}""";

        var without = AwJson.Deserialize<ItemOpenRequested>(Encoding.UTF8.GetBytes(plain), SliceHarness.Json).Value;
        var with = without with { Effort = "high" };
        var roundTripped = AwJson.Deserialize<ItemOpenRequested>(AwJson.Serialize(with, SliceHarness.Json), SliceHarness.Json).Value;

        Assert.Null(without.Effort);
        Assert.Equal(plain, Encoding.UTF8.GetString(AwJson.Serialize(without, SliceHarness.Json)));
        Assert.Equal("high", roundTripped.Effort);
    }

    [Fact]
    public async Task An_open_copies_its_effort_into_the_launch_request_and_launch_started()
    {
        await Boot();
        using var caller = _rig.Caller();
        var asked = new ItemOpenRequested(_first, A.FirstItemId, LaunchMode.Open, AgentId.From("claude-code"), "click") { Card = _card, CardKnown = true, Model = "opus", Effort = "high" };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + _first.Value, A.FirstItemId);

        Assert.True(await _rig.Launch(Assert.Single(await _rig.Tick(), static p => p.Request.Launch == _first)));

        Assert.Equal("high", Assert.Single(_rig.Launcher.Requests).Effort);
        var started = Assert.Single(_rig.Recorded(EventTypes.LaunchStarted).Select(_rig.Payload<LaunchStarted>), static s => s.Launch == _first);
        Assert.Equal("high", started.Effort);
    }

    [Fact]
    public async Task A_takeover_copies_its_effort_into_the_launch_request()
    {
        await Boot();
        await Ended(_first, model: "sonnet", effort: "low");
        using var caller = _rig.Caller();
        var asked = new ItemOpenRequested(_second, A.FirstItemId, LaunchMode.Open, AgentId.From("codex"), "click") { Card = _card, CardKnown = true, TakesOverFrom = _first, Model = "gpt-5.4", Effort = "xhigh" };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + _second.Value, A.FirstItemId);

        Assert.True(await _rig.Launch(Assert.Single(await _rig.Tick(), static p => p.Request.Launch == _second)));

        var request = Assert.Single(_rig.Launcher.Requests);
        Assert.Equal(("gpt-5.4", "xhigh", Tree), (request.Model, request.Effort, request.Worktree));
    }

    [Theory]
    [InlineData("high")]
    [InlineData(null)]
    public async Task A_resume_with_no_effort_keeps_the_ended_launch_effort(string? recorded)
    {
        await Boot();
        await Ended(_first, model: "opus", effort: recorded);
        using var caller = _rig.Caller();
        var asked = new ItemOpenRequested(_second, A.FirstItemId, LaunchMode.Resume, AgentId.From("claude-code"), "default") { Card = _card, CardKnown = true, Resumes = _first };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + _second.Value, A.FirstItemId);

        Assert.True(await _rig.Launch(Assert.Single(await _rig.Tick(), static p => p.Request.Launch == _second)));

        Assert.Equal(recorded, Assert.Single(_rig.Launcher.Requests).Effort);
        var started = Assert.Single(_rig.Recorded(EventTypes.LaunchStarted).Select(_rig.Payload<LaunchStarted>), static s => s.Launch == _second);
        Assert.Equal(recorded, started.Effort);
    }

    [Fact]
    public async Task A_resume_with_an_explicit_effort_uses_the_requests_effort_over_the_ended_one()
    {
        await Boot();
        await Ended(_first, model: "opus", effort: "low");
        using var caller = _rig.Caller();
        var asked = new ItemOpenRequested(_second, A.FirstItemId, LaunchMode.Resume, AgentId.From("claude-code"), "click") { Card = _card, CardKnown = true, Resumes = _first, Effort = "max" };
        await _rig.Append(EventTypes.ItemOpenRequested, asked, "item.open-requested:" + _second.Value, A.FirstItemId);

        Assert.True(await _rig.Launch(Assert.Single(await _rig.Tick(), static p => p.Request.Launch == _second)));

        Assert.Equal("max", Assert.Single(_rig.Launcher.Requests).Effort);
    }
}
