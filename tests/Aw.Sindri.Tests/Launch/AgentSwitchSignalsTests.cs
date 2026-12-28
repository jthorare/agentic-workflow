using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Launch.Usage;
using Aw.Sindri.Infrastructure.Workflows;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Launch;

/// <summary>When a live node session is closed to continue on another agent (#5696).</summary>
[Lane(TestLane.Integration)]
public sealed class AgentSwitchSignalsTests
{
    private static readonly LaunchId _launch = LaunchId.From("LCH-" + new string('a', 32));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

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

    [Fact]
    public async Task A_codex_turn_says_its_session_when_the_limit_was_and_whose_account_it_is()
    {
        using var home = new TempHome();
        var own = Path.Combine(home.Path, "own");
        var separate = Path.Combine(home.Path, "separate");
        _ = Directory.CreateDirectory(own);
        _ = Directory.CreateDirectory(separate);
        const string Hit = """{"timestamp":"2026-10-19T21:05:00Z","type":"event_msg","payload":{"type":"task_complete","error":{"codex_error_info":"usage_limit_exceeded"}}}""";
        await File.WriteAllTextAsync(Path.Combine(own, "rollout-a.jsonl"), """{"type":"session_meta","payload":{"id":"a","cwd":"/work/a"}}""" + "\n" + Hit + "\n", Token);
        await File.WriteAllTextAsync(Path.Combine(separate, "rollout-b.jsonl"), """{"type":"session_meta","payload":{"id":"b","cwd":"/work/b"}}""" + "\n" + Hit + "\n", Token);

        var turns = new CodexLimits([own, separate]).Turns(new HashSet<string>(StringComparer.Ordinal) { "/work/a", "/work/b" }, DateTimeOffset.UnixEpoch);

        var at = new DateTimeOffset(2026, 10, 19, 21, 5, 0, TimeSpan.Zero);
        Assert.Equal([new CodexTurn("a", "/work/a", at, OwnAccount: true), new CodexTurn("b", "/work/b", at, OwnAccount: false)], turns.OrderBy(static t => t.SessionId, StringComparer.Ordinal));
    }

    private static AgentSwitchSignals Signals(FakeLaunchFiles files, string? setting = null) =>
        new(files, new Approved(new SindriProfile(1, "thor", Workflow: new WorkflowSettings(Agent: new WorkflowAgentSettings(SwitchOnLimit: setting)))));

    private sealed class Approved(SindriProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<LoadedProfile?>>(new LoadedProfile(profile, ProfileHashing.Of("profile"u8), "/home/profile.yaml"));
    }
}
