using System.Globalization;
using System.Runtime.Versioning;
using System.Text.Json;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Sessions;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Sessions;

/// <summary>The aw:fleet hook's state files (collector spec §4.1 step 4, §5.4): the contract fixtures read as the manifest says; pruning is safe.</summary>
[UnsupportedOSPlatform("windows")]
public sealed class FleetStateFilesTests
{
    private static readonly AgentId[] _providers = [AgentId.From("claude-code"), AgentId.From("codex"), AgentId.From("cursor")];

    [Fact, Trait("Lane", "integration")]
    public void Every_valid_fixture_reads_and_no_invalid_one_does()
    {
        var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(SessionFixtures.Fleet, "manifest.json")));
        var valid = manifest.RootElement.GetProperty("fixtures").EnumerateArray()
            .Where(static f => f.GetProperty("schema").GetString() == "valid")
            .Select(static f => f.GetProperty("file").GetString()).ToList();

        var read = new FleetStateFiles(SessionFixtures.Fleet, _providers, pruning: false).Read(TestContext.Current.CancellationToken).Value;

        Assert.NotEmpty(valid);
        Assert.Equal(valid.Count, read.Count);
        var asking = read.Single(static f => f.State == HookState.Asking && f.Tool == "Bash" && f.Provider.Value == "claude-code" && f.Cwd is not null && f.Transcript is not null && f.AgentPid is not null);
        Assert.Equal(AskingReason.Approval, asking.Reason);
        Assert.Null(asking.ToolAt);
    }

    [Fact, Trait("Lane", "integration")]
    public void A_running_file_carries_the_last_tool_name_and_when_it_ran()
    {
        var read = new FleetStateFiles(SessionFixtures.Fleet, _providers, pruning: false).Read(TestContext.Current.CancellationToken).Value;

        var running = read.Where(static f => f.State == HookState.Running && f.Tool is not null).OrderBy(static f => f.Tool, StringComparer.Ordinal).ToList();

        Assert.Equal(2, running.Count);
        Assert.Equal("Bash", running[0].Tool);
        Assert.Equal("mcp__github__get_issue", running[1].Tool);
        Assert.All(running, static f => Assert.Equal(new DateTimeOffset(2026, 10, 16, 11, 2, 3, 123, TimeSpan.Zero), f.ToolAt));
        Assert.All(running, static f => Assert.Null(f.Reason));
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData(60, false, true)]   // same time and size: not opened again, so the old state stands
    [InlineData(60, true, false)]   // a moved write time: read again
    [InlineData(0, false, false)]   // written just now: a second write can share the time, so it is read again
    public void A_state_file_is_parsed_again_only_when_it_may_have_changed(int ageSeconds, bool moved, bool kept)
    {
        var now = new DateTimeOffset(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);
        using var fleet = new TempFleet();
        fleet.Write("claude-code", "one", now);
        var path = Path.Combine(fleet.Root, "claude-code", "one.json");
        var written = now.UtcDateTime.AddSeconds(-ageSeconds);
        File.SetLastWriteTimeUtc(path, written);
        var files = new FleetStateFiles(fleet.Root, _providers, pruning: false, new FakeTimeProvider(now));
        _ = Assert.Single(files.Read(TestContext.Current.CancellationToken).Value);

        File.WriteAllText(path, new string('x', (int)new FileInfo(path).Length));
        File.SetLastWriteTimeUtc(path, moved ? written.AddSeconds(1) : written);

        Assert.Equal(kept ? 1 : 0, files.Read(TestContext.Current.CancellationToken).Value.Count);
    }

    [Fact, Trait("Lane", "integration")]
    public void Prune_deletes_only_old_dead_files_in_a_marked_private_directory()
    {
        using var fleet = new TempFleet();
        var now = new DateTimeOffset(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);
        fleet.Write("claude-code", "old-dead", now.AddHours(-25));
        fleet.Write("claude-code", "old-live", now.AddHours(-25));
        fleet.Write("claude-code", "recent-dead", now.AddHours(-1));
        fleet.Write("codex", "unmarked-old", now.AddHours(-30), marker: false);

        var pruned = fleet.Files(pruning: true).Prune([new SessionRef(AgentId.From("claude-code"), SessionId.From("old-live"))], now);

        Assert.Equal(1, pruned);
        Assert.Equal(["old-live.json", "recent-dead.json"], fleet.Names("claude-code"));
        Assert.Equal(["unmarked-old.json"], fleet.Names("codex"));
    }

    [Fact, Trait("Lane", "integration")]
    public void Prune_does_nothing_under_a_test_override_in_a_git_work_tree_or_for_a_file_that_does_not_validate()
    {
        var now = new DateTimeOffset(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);
        using var fleet = new TempFleet();
        fleet.Write("claude-code", "old-dead", now.AddHours(-48));
        File.WriteAllText(Path.Combine(fleet.Root, "claude-code", "notes.json"), """{ "hello": "world" }""");

        Assert.Equal(0, fleet.Files(pruning: false).Prune([], now));
        Directory.CreateDirectory(Path.Combine(fleet.Root, ".git"));
        Assert.Equal(0, fleet.Files(pruning: true).Prune([], now));
        Directory.Delete(Path.Combine(fleet.Root, ".git"));
        Assert.Equal(1, fleet.Files(pruning: true).Prune([], now));
        Assert.Equal(["notes.json"], fleet.Names("claude-code"));
    }

    [Fact, Trait("Lane", "integration")]
    public void Prune_caps_a_provider_directory_at_512_files_dropping_the_oldest_dead_first()
    {
        using var fleet = new TempFleet();
        var now = new DateTimeOffset(2026, 10, 16, 12, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < FleetStateFiles.MaxPerProvider + 3; i++)
        {
            fleet.Write("claude-code", "s" + i.ToString("D4", CultureInfo.InvariantCulture), now.AddMinutes(-i));
        }

        var pruned = fleet.Files(pruning: true).Prune([], now);

        Assert.Equal(3, pruned);
        Assert.Equal(FleetStateFiles.MaxPerProvider, fleet.Names("claude-code").Count);
        Assert.DoesNotContain("s0514.json", fleet.Names("claude-code"), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public void The_env_names_the_hook_wrote_are_read_and_a_bad_rex_block_or_an_unlisted_name_is_dropped()
    {
        using var fleet = new TempFleet();
        var at = new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);
        fleet.Write("antigravity", "agy-1", at, env: """{ "REX_BLOCK": "blk_01.ab:c-d", "AW_META_TEAM": "aw-dec15", "AW_META_LANE": "boards", "TERM_PROGRAM": "WezTerm", "HOME": "/home/x" }""");
        fleet.Write("codex", "cdx-1", at, env: """{ "REX_BLOCK": "../escape", "TERM_PROGRAM": "iTerm.app" }""");
        fleet.Write("claude-code", "clc-1", at);

        var read = fleet.Files(pruning: false).Read(TestContext.Current.CancellationToken).Value.ToDictionary(static f => f.Session.Value, StringComparer.Ordinal);

        Assert.Equal(3, read.Count);
        Assert.Equal("antigravity", read["agy-1"].Provider.Value);
        Assert.Equal(
            ["AW_META_LANE=boards", "AW_META_TEAM=aw-dec15", "REX_BLOCK=blk_01.ab:c-d", "TERM_PROGRAM=WezTerm"],
            read["agy-1"].Env.Select(static e => e.Key + "=" + e.Value).Order(StringComparer.Ordinal),
            StringComparer.Ordinal);
        Assert.Equal(["TERM_PROGRAM=iTerm.app"], read["cdx-1"].Env.Select(static e => e.Key + "=" + e.Value), StringComparer.Ordinal);
        Assert.Empty(read["clc-1"].Env);
    }

    [Fact, Trait("Lane", "integration")]
    public void Read_for_named_sessions_enforces_provider_and_session_id_guards()
    {
        using var fleet = new TempFleet();
        var at = new DateTimeOffset(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);
        fleet.Write("claude-code", "live-1", at, env: """{ "REX_BLOCK": "blk-1" }""");
        fleet.Write("claude-code", "other-2", at, env: """{ "REX_BLOCK": "blk-2" }""");
        fleet.Write("unknown-prov", "u-1", at, env: """{ "REX_BLOCK": "blk-u" }""");
        // Mismatched sessionId inside file vs filename: must be rejected by state.Session == session.Id
        File.WriteAllText(
            Path.Combine(fleet.Root, "claude-code", "spoof-file.json"),
            $$"""{ "schema": 1, "provider": "claude-code", "sessionId": "different-id", "event": "Stop", "state": "idle", "at": "{{at:O}}", "env": { "REX_BLOCK": "blk-spoof" } }""");

        SessionRef[] query =
        [
            new(AgentId.From("claude-code"), SessionId.From("live-1")),
            new(AgentId.From("claude-code"), SessionId.From("missing-id")),
            new(AgentId.From("claude-code"), SessionId.From("spoof-file")),
            new(AgentId.From("unknown-prov"), SessionId.From("u-1")),
        ];

        var read = fleet.Files(pruning: false).Read(query, TestContext.Current.CancellationToken).Value;

        var only = Assert.Single(read);
        Assert.Equal("live-1", only.Session.Value);
        Assert.Equal("blk-1", only.Env["REX_BLOCK"]);
    }
}
