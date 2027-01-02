using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>The launcher-owned per-launch files on disk (API spec §8.1, launcher L-9): the secret's hash, the capture rule and the reported id, and their cleanup.</summary>
[Lane(TestLane.Unit)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class LaunchFileStoreTests : LaunchFilesContract, IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("aw-launchfiles-").FullName;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private LauncherOptions Options => new(_home);

    private string Launches => Options.LaunchesDirectory;

    private static LaunchId Second => LaunchId.From("LCH-00000000000000000000000000000002");

    protected override ILaunchFiles Create() => new LaunchFileStore(Options);

    protected override void Open(ILaunchFiles files, LaunchId launch, string proof)
    {
        _ = Directory.CreateDirectory(Launches);   // the launcher makes it before a launch runs
        LaunchSecrets.Write(Options.SecretsDirectory, launch, proof);
    }

    private string Seed(string name, DateTimeOffset modified)
    {
        _ = Directory.CreateDirectory(Launches);
        var path = Path.Combine(Launches, name);
        File.WriteAllText(path, "x\n");
        File.SetLastWriteTimeUtc(path, modified.UtcDateTime);
        return path;
    }

    [Fact]
    public void A_switch_request_keeps_its_pick_until_it_is_replaced_or_taken_back()
    {
        var files = Create();
        Open(files, A.FirstLaunchId, "p-1");

        Expect.True(files.RequestSwitch(A.FirstLaunchId, new SwitchPick("codex", "gpt-5")));
        Expect.Equal(new SwitchPick("codex", "gpt-5"), files.SwitchPicked(A.FirstLaunchId));
        Expect.True(files.RequestSwitch(A.FirstLaunchId, new SwitchPick("claude-code")));
        Expect.Equal(new SwitchPick("claude-code"), files.SwitchPicked(A.FirstLaunchId));
        Expect.True(files.RequestSwitch(A.FirstLaunchId));
        Expect.Equal((true, null), (files.SwitchRequested(A.FirstLaunchId), files.SwitchPicked(A.FirstLaunchId)));
        files.CancelSwitch(A.FirstLaunchId);
        Expect.Equal((false, null), (files.SwitchRequested(A.FirstLaunchId), files.SwitchPicked(A.FirstLaunchId)));
    }

    [Fact]
    public void Forget_deletes_the_hash_the_capture_rule_and_the_reported_id()
    {
        var files = Create();
        Open(files, A.FirstLaunchId, "p-1");
        var capture = Seed(LaunchFiles.CaptureName(A.FirstLaunchId), KnownInstants.Epoch);
        var id = Seed(LaunchFiles.SessionIdName(A.FirstLaunchId), KnownInstants.Epoch);
        var other = Seed(LaunchFiles.CaptureName(Second), KnownInstants.Epoch);

        files.Forget(A.FirstLaunchId);

        Expect.Equal((false, false, false, true), (File.Exists(LaunchSecrets.PathFor(Options.SecretsDirectory, A.FirstLaunchId)), File.Exists(capture), File.Exists(id), File.Exists(other)));
    }

    // why: the session's end deletes the hook's file and so does the next prompt; a later press must still know the conversation exists
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_turn_once_seen_is_still_known_after_its_file_is_gone(bool sessionEnded)
    {
        var files = Create();
        Open(files, A.FirstLaunchId, "p-1");
        var turn = Seed(LaunchFiles.TurnEndedName(A.FirstLaunchId), KnownInstants.Epoch);
        if (sessionEnded)
        {
            files.Forget(A.FirstLaunchId);
        }
        else
        {
            _ = files.TurnEndedAt(A.FirstLaunchId);
            File.Delete(turn);
        }

        Expect.Equal((true, false, false), (files.HadTurn(A.FirstLaunchId), File.Exists(turn), files.HadTurn(Second)));
    }

    [Fact]
    public void TurnEndedAt_is_when_the_stop_hook_touched_its_file_and_null_without_it()
    {
        var files = Create();
        Expect.True(files.TurnEndedAt(A.FirstLaunchId) is null);
        _ = Seed(LaunchFiles.TurnEndedName(A.FirstLaunchId), KnownInstants.Epoch);

        Expect.Equal((KnownInstants.Epoch, true), (files.TurnEndedAt(A.FirstLaunchId)!.Value, files.TurnEndedAt(Second) is null));
    }

    [Fact]
    public void TurnFailedAt_and_ToolRunning_read_the_StopFailure_and_PreToolUse_files()
    {
        var files = Create();
        Expect.Equal((true, false), (files.TurnFailedAt(A.FirstLaunchId) is null, files.ToolRunning(A.FirstLaunchId)));
        _ = Seed(LaunchFiles.TurnFailedName(A.FirstLaunchId), KnownInstants.Epoch);
        _ = Seed(LaunchFiles.ToolRunningName(A.FirstLaunchId), KnownInstants.Epoch);

        Expect.Equal((KnownInstants.Epoch, true, true), (files.TurnFailedAt(A.FirstLaunchId)!.Value, files.ToolRunning(A.FirstLaunchId), files.TurnFailedAt(Second) is null));
    }

    [Fact]
    public void OwnerPromptedAt_reads_its_own_file_and_an_older_hooks_one_file_without_it()
    {
        var files = Create();
        Expect.True(files.OwnerPromptedAt(A.FirstLaunchId) is null);
        _ = Seed(LaunchFiles.PromptedName(A.FirstLaunchId), KnownInstants.Epoch.AddMinutes(1));
        Expect.Equal(KnownInstants.Epoch.AddMinutes(1), files.OwnerPromptedAt(A.FirstLaunchId)!.Value);

        var path = Seed(LaunchFiles.OwnerPromptedName(A.FirstLaunchId), KnownInstants.Epoch);
        Expect.Equal(KnownInstants.Epoch, files.OwnerPromptedAt(A.FirstLaunchId)!.Value);

        files.Forget(A.FirstLaunchId);
        Expect.True(!File.Exists(path));
    }

    [Fact]
    public void Forget_deletes_the_turn_failed_tool_running_and_nudged_files()
    {
        var files = Create();
        var paths = new[] { LaunchFiles.TurnFailedName(A.FirstLaunchId), LaunchFiles.ToolRunningName(A.FirstLaunchId), LaunchFiles.BackgroundWorkName(A.FirstLaunchId), LaunchFiles.BackgroundSinceName(A.FirstLaunchId), LaunchFiles.WaitingNotedName(A.FirstLaunchId), LaunchFiles.NudgedName(A.FirstLaunchId) }.Select(name => Seed(name, KnownInstants.Epoch)).ToList();

        files.Forget(A.FirstLaunchId);

        Expect.True(paths.TrueForAll(static path => !File.Exists(path)));
    }

    [Fact]
    public void BackgroundSince_is_when_the_stop_hook_wrote_its_file()
    {
        var files = Create();
        Expect.True(files.BackgroundSince(A.FirstLaunchId) is null);
        _ = Seed(LaunchFiles.BackgroundSinceName(A.FirstLaunchId), KnownInstants.Epoch);

        Expect.Equal(KnownInstants.Epoch, files.BackgroundSince(A.FirstLaunchId)!.Value);
    }

    [Fact]
    public void LockWait_reads_the_waiters_file_ignores_anything_else_and_Forget_deletes_it()
    {
        var files = Create();
        Expect.True(files.LockWait(A.FirstLaunchId) is null);
        var path = Seed(LaunchFiles.LockWaitName(A.FirstLaunchId), KnownInstants.Epoch);
        foreach (var junk in new[] { string.Empty, "soon qa-stack", "100 some-other-lock", "100 qa-stack extra", "999999999999999 qa-stack" })
        {
            File.WriteAllText(path, junk);
            Expect.True(files.LockWait(A.FirstLaunchId) is null);
        }

        File.WriteAllText(path, "100 heavy-job\n");
        File.SetLastWriteTimeUtc(path, KnownInstants.Epoch.UtcDateTime);
        Expect.Equal(new LaunchLockWait("heavy-job", DateTimeOffset.FromUnixTimeSeconds(100), KnownInstants.Epoch), files.LockWait(A.FirstLaunchId));

        files.Forget(A.FirstLaunchId);
        Expect.True(!File.Exists(path));
    }

    [Fact]
    public void Forget_deletes_the_turn_file_and_the_startup_sweep_removes_a_stale_one()
    {
        var now = KnownInstants.Epoch.AddHours(1);
        var files = Create();
        var forgotten = Seed(LaunchFiles.TurnEndedName(A.FirstLaunchId), now);
        var stale = Seed(LaunchFiles.TurnEndedName(Second), now.AddMinutes(-5));

        files.Forget(A.FirstLaunchId);
        var removed = files.SweepStale(now, TimeSpan.FromSeconds(60), static _ => false);

        Expect.Equal((1, false, false), (removed, File.Exists(forgotten), File.Exists(stale)));
    }

    [Fact]
    public void Startup_sweep_removes_stale_per_launch_files()
    {
        var now = KnownInstants.Epoch.AddHours(1);
        var files = Create();
        var stale = Seed(LaunchFiles.CaptureName(A.FirstLaunchId), now.AddSeconds(-61));
        var staleId = Seed(LaunchFiles.SessionIdName(A.FirstLaunchId), now.AddSeconds(-61));
        var fresh = Seed(LaunchFiles.CaptureName(Second), now.AddSeconds(-59));
        var stranger = Seed("notes.txt", now.AddHours(-5));

        var removed = files.SweepStale(now, TimeSpan.FromSeconds(60), static _ => false);

        Expect.Equal((2, false, false, true, true), (removed, File.Exists(stale), File.Exists(staleId), File.Exists(fresh), File.Exists(stranger)));
    }

    [Fact]
    public void Startup_sweep_removes_a_secret_file_no_wrap_ever_read_but_not_a_live_launchs()
    {
        var now = KnownInstants.Epoch.AddHours(1);
        var files = Create();
        LaunchSecrets.Write(Options.SecretsDirectory, A.FirstLaunchId, "never-read");
        LaunchSecrets.Write(Options.SecretsDirectory, Second, "still-needed");
        File.SetLastWriteTimeUtc(LaunchSecrets.SecretPathFor(Options.SecretsDirectory, A.FirstLaunchId), now.AddMinutes(-5).UtcDateTime);
        File.SetLastWriteTimeUtc(LaunchSecrets.SecretPathFor(Options.SecretsDirectory, Second), now.AddMinutes(-5).UtcDateTime);

        var removed = files.SweepStale(now, TimeSpan.FromSeconds(60), static launch => launch.Equals(Second));

        Expect.Equal((1, false, true), (removed, File.Exists(LaunchSecrets.SecretPathFor(Options.SecretsDirectory, A.FirstLaunchId)), File.Exists(LaunchSecrets.SecretPathFor(Options.SecretsDirectory, Second))));
    }

    [Fact]
    public void Startup_sweep_removes_an_old_cursor_sidecar_but_not_a_live_launchs()
    {
        var now = KnownInstants.Epoch.AddHours(1);
        var files = Create();
        var old = CursorPolicyFile.SidecarFor(Options.PolicyDirectory, A.FirstLaunchId);
        var live = CursorPolicyFile.SidecarFor(Options.PolicyDirectory, Second);
        _ = Directory.CreateDirectory(Options.PolicyDirectory);
        foreach (var path in new[] { old, live })
        {
            File.WriteAllText(path, "/work/wt/.cursor/cli.json");
            File.SetLastWriteTimeUtc(path, now.AddMinutes(-5).UtcDateTime);
        }

        var removed = files.SweepStale(now, TimeSpan.FromSeconds(60), static launch => launch.Equals(Second));

        Expect.Equal((1, false, true), (removed, File.Exists(old), File.Exists(live)));
    }

    [Fact]
    public void Startup_sweep_keeps_the_files_of_a_launch_with_a_live_session()
    {
        var now = KnownInstants.Epoch.AddHours(1);
        var files = Create();
        var kept = Seed(LaunchFiles.CaptureName(A.FirstLaunchId), now.AddMinutes(-10));

        var removed = files.SweepStale(now, TimeSpan.FromSeconds(60), static launch => launch.Equals(A.FirstLaunchId));

        Expect.Equal((0, true), (removed, File.Exists(kept)));
    }

    // why: the second is an agent that already ran when this version was installed; it has no start mark
    [Theory]
    [InlineData(".started")]
    [InlineData(".turn-ended")]
    [InlineData(".prompted")]
    [InlineData(".tool-running")]
    public void Any_report_of_the_session_says_the_agent_started_also_after_a_restart(string report)
    {
        AwaitStart();
        var before = Create().Started(A.FirstLaunchId);
        _ = Seed(A.FirstLaunchId.Value + report, KnownInstants.Epoch);

        Expect.Equal((false, true), (before, Create().Started(A.FirstLaunchId)));
    }

    // why: codex, and an agent that ran before the start hook came, report nothing Sindri waits for
    [Fact]
    public void An_agent_with_no_start_hook_is_not_waited_for() => Expect.True(Create().Started(A.FirstLaunchId));

    private void AwaitStart()
    {
        _ = Directory.CreateDirectory(Options.PolicyDirectory);
        File.WriteAllText(Path.Combine(Options.PolicyDirectory, A.FirstLaunchId.Value + ".start-hook"), string.Empty);
    }

    [Fact]
    public void Forget_deletes_the_wrap_notes_in_both_locations()
    {
        var files = Create();
        var primary = SeedWrap(A.FirstLaunchId, KnownInstants.Epoch);
        var fallback = Seed(LaunchFiles.WrapLogName(A.FirstLaunchId), KnownInstants.Epoch);
        var otherPrimary = SeedWrap(Second, KnownInstants.Epoch);
        var otherFallback = Seed(LaunchFiles.WrapLogName(Second), KnownInstants.Epoch);

        files.Forget(A.FirstLaunchId);

        Expect.Equal((false, false, true, true), (File.Exists(primary), File.Exists(fallback), File.Exists(otherPrimary), File.Exists(otherFallback)));
    }

    [Fact]
    public void Startup_sweep_removes_stale_wrap_notes_in_both_locations_but_keeps_fresh_live_and_unrelated_files()
    {
        var now = KnownInstants.Epoch.AddHours(1);
        var third = LaunchId.From("LCH-00000000000000000000000000000003");
        var files = Create();
        var stalePrimary = SeedWrap(A.FirstLaunchId, now.AddSeconds(-61));
        var staleFallback = Seed(LaunchFiles.WrapLogName(A.FirstLaunchId), now.AddSeconds(-61));
        var livePrimary = SeedWrap(Second, now.AddMinutes(-5));
        var liveFallback = Seed(LaunchFiles.WrapLogName(Second), now.AddMinutes(-5));
        var freshPrimary = SeedWrap(third, now.AddSeconds(-59));
        var stranger = Path.Combine(Options.WrapsDirectory, "notes.txt");
        File.WriteAllText(stranger, "keep\n");
        File.SetLastWriteTimeUtc(stranger, now.AddHours(-5).UtcDateTime);

        var launches = files.Launches();
        Assert.Contains(A.FirstLaunchId, launches);
        Assert.Contains(Second, launches);
        var removed = files.SweepStale(now, TimeSpan.FromSeconds(60), static launch => launch.Equals(Second));

        Expect.Equal((2, false, false, true, true, true, true), (removed, File.Exists(stalePrimary), File.Exists(staleFallback), File.Exists(livePrimary), File.Exists(liveFallback), File.Exists(freshPrimary), File.Exists(stranger)));
    }

    private string SeedWrap(LaunchId launch, DateTimeOffset modified)
    {
        _ = Directory.CreateDirectory(Options.WrapsDirectory);
        var path = Path.Combine(Options.WrapsDirectory, launch.Value + ".log");
        File.WriteAllText(path, "2026-01-01T00:00:00Z heartbeat refused: away\n");
        File.SetLastWriteTimeUtc(path, modified.UtcDateTime);
        return path;
    }

    [Fact]
    public void The_secret_hash_directory_is_not_under_launches() => Expect.True(!Options.SecretsDirectory.StartsWith(Launches, StringComparison.Ordinal));
}
