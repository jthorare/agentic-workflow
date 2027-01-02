using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Launch.Usage;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Launch;

/// <summary>When a live node session is closed to continue on another agent (#5696).</summary>
[Lane(TestLane.Integration)]
public sealed class AgentSwitchSignalsTests
{
    private static readonly LaunchId _launch = LaunchId.From("LCH-" + new string('a', 32));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_quota_refusal_survives_an_exit_between_polls()
    {
        var files = new FakeLaunchFiles();
        files.MarkQuotaRefused(_launch);
        var sessions = new FakeAgentSessions();
        sessions.End(_launch, SessionEndReason.Exit);
        var watch = new AgentSessionWatch(sessions, AgentRuntimeOptions.Default, new ReportRefusals(), Signals(files));

        var result = await watch.Watch(_launch, static () => { }, Token);

        Assert.Equal(AgentSessionEnd.QuotaUnknown, result.EndedAs);
    }

    [Fact]
    public async Task An_unreadable_reservation_overrides_a_limit_and_a_pending_switch()
    {
        var files = new FakeLaunchFiles();
        _ = files.RequestSwitch(_launch);
        files.HitLimit(_launch);
        files.MarkQuotaRefused(_launch);
        Assert.Equal(AgentSessionEnd.QuotaUnknown, await Signals(files).Check(_launch, Token));
    }

    [Fact]
    public async Task Disabling_automatic_pivots_still_allows_a_manual_switch()
    {
        var files = new FakeLaunchFiles();
        var profile = new SindriProfile(1, "thor") { Quota = new QuotaSettings(AutoPivotEnabled: false) };
        var signals = new AgentSwitchSignals(files, new Approved(profile));
        files.HitLimit(_launch);
        Assert.Null(await signals.Check(_launch, Token));
        _ = files.RequestSwitch(_launch);
        Assert.Equal(AgentSessionEnd.SwitchRequested, await signals.Check(_launch, Token));
    }

    [Fact]
    public async Task A_pause_at_the_daily_cap_keeps_the_work_with_its_agent_for_the_day_but_not_from_a_manual_switch()
    {
        var files = new FakeLaunchFiles();
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(new DateTimeOffset(2027, 1, 2, 12, 0, 0, TimeSpan.Zero));
        var quota = new Testing.Billing.FakeExtraUsageStore();
        var signals = new AgentSwitchSignals(files, new Approved(new SindriProfile(1, "thor")), quota: quota, clock: clock);
        files.HitLimit(_launch);
        _ = await quota.RefusedAsync(_launch, 1, clock.GetUtcNow(), Token);
        Assert.Equal(AgentSessionEnd.UsageLimit, await signals.Check(_launch, Token));
        _ = await quota.DecideAsync(new(_launch, Core.Billing.ExtraUsageAction.Pause), clock.GetUtcNow(), Token);
        Assert.Null(await signals.Check(_launch, Token));
        clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(AgentSessionEnd.UsageLimit, await signals.Check(_launch, Token));
        _ = files.RequestSwitch(_launch);
        Assert.Equal(AgentSessionEnd.SwitchRequested, await signals.Check(_launch, Token));
    }

    [Fact]
    public async Task A_manual_switch_waits_for_the_turn_to_end()
    {
        var files = new FakeLaunchFiles();
        files.StartTurn(_launch);
        _ = files.RequestSwitch(_launch);
        var signals = Signals(files);
        Assert.Null(await signals.Check(_launch, Token));
        files.EndTurn(_launch, DateTimeOffset.UnixEpoch);
        Assert.Equal(AgentSessionEnd.SwitchRequested, await signals.Check(_launch, Token));
    }

    [Fact]
    public async Task The_watch_hands_the_picked_agent_and_model_on_and_a_pick_taken_back_switches_nothing()
    {
        var files = new FakeLaunchFiles();
        var sessions = new FakeAgentSessions();
        var watch = new AgentSessionWatch(sessions, AgentRuntimeOptions.Default, new ReportRefusals(), Signals(files));
        files.EndTurn(_launch, DateTimeOffset.UnixEpoch);
        _ = files.RequestSwitch(_launch, new SwitchPick("codex", "gpt-5"));

        var result = await watch.Watch(_launch, static () => { }, Token);

        Assert.Equal((AgentSessionEnd.SwitchRequested, new SwitchPick("codex", "gpt-5")), (result.EndedAs, result.Pick));
        files.CancelSwitch(_launch);
        Assert.Null(await Signals(files).Check(_launch, Token));
        Assert.True(Signals(files).TakenBack(_launch, AgentSessionEnd.SwitchRequested));
    }

    [Fact]
    public async Task A_held_session_is_left_alone_whatever_it_says()
    {
        var files = new FakeLaunchFiles();
        files.HitLimit(_launch);
        _ = files.RequestSwitch(_launch);
        files.MarkTakenOver(_launch, taken: true);

        Assert.Null(await Signals(files).Check(_launch, Token));

        files.MarkTakenOver(_launch, taken: false);
        Assert.Equal(AgentSessionEnd.SwitchRequested, await Signals(files).Check(_launch, Token));
    }

    [Theory]
    [InlineData(null, AgentSessionEnd.UsageLimit)]
    [InlineData("on", AgentSessionEnd.UsageLimit)]
    [InlineData("off", null)]
    public async Task The_profile_turns_the_automatic_switch_off(string? setting, AgentSessionEnd? expected)
    {
        var files = new FakeLaunchFiles();
        files.HitLimit(_launch);

        Assert.Equal(expected, await Signals(files, setting).Check(_launch, Token));
    }

    [Theory]
    [InlineData("  ⎿ API Error: 400 unknown provider for model claude-opus-4-6\n❯ \n", AgentSessionEnd.UsageLimit)]
    [InlineData("  ⎿ API Error: 400 unknown provider for model claude-opus-4-6\n────────────────────\n❯ Try \"fix typecheck errors\"\n────────────────────\n  bypass permissions\n", AgentSessionEnd.UsageLimit)]
    [InlineData("API Error: 400 {\"error\":{\"message\":\"unknown provider for model claude-sonnet-4-6\"}}", AgentSessionEnd.UsageLimit)]
    [InlineData("  ⎿ API Error: 400 unknown provider for model claude-opus-4-6\n❯ try again\n", null)]
    [InlineData("The test checks for API Error: 400 unknown provider for model foo.", null)]
    public async Task A_proxy_400_unknown_provider_error_in_the_pane_trips_usage_limit(string tail, AgentSessionEnd? expected)
    {
        var files = new FakeLaunchFiles();

        Assert.Equal(expected, await Signals(files, terminal: new FixedTail(tail)).Check(_launch, Token));
    }

    [Theory]
    [InlineData("""{"type":"event_msg","payload":{"type":"task_complete","error":{"codex_error_info":"usage_limit_exceeded"}}}""", true)]
    [InlineData("""{"type":"event_msg","payload":{"type":"task_complete","error":{"codex_error_info":"other"}}}""", false)]
    [InlineData("""{"type":"event_msg","payload":{"type":"task_complete","error":{"codex_error_info":"usage_limit_exceeded"}}}""" + "\n" + """{"type":"event_msg","payload":{"type":"task_started"}}""", false)]
    public async Task A_codex_limit_is_read_from_the_newest_turn_of_the_rollout_in_the_worktree(string turns, bool expected)
    {
        using var home = new TempHome();
        _ = Directory.CreateDirectory(home.Path);
        await File.WriteAllTextAsync(Path.Combine(home.Path, "rollout-1.jsonl"), """{"type":"session_meta","payload":{"cwd":"/work/wt"}}""" + "\n" + turns + "\n", Token);
        var limits = new CodexLimits([home.Path]);

        Assert.Equal(expected, limits.Stopped("/work/wt", DateTimeOffset.UnixEpoch));
        Assert.False(limits.Stopped("/work/other", DateTimeOffset.UnixEpoch));
    }

    private static AgentSwitchSignals Signals(FakeLaunchFiles files, string? setting = null, ILaunchTerminal? terminal = null) =>
        new(files, new Approved(new SindriProfile(1, "thor", Workflow: new WorkflowSettings(Agent: new WorkflowAgentSettings(SwitchOnLimit: setting)))), terminal: terminal);

    private sealed class FixedTail(string tail) : ILaunchTerminal
    {
        public ValueTask<string?> Tail(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(tail);
    }

    private sealed class Approved(SindriProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<LoadedProfile?>>(new LoadedProfile(profile, ProfileHashing.Of("profile"u8), "/home/profile.yaml"));
    }
}
