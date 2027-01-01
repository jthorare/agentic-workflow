using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Infrastructure.Launch.Usage;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Launch.Usage;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Launch;

public sealed class UsageReadCacheMigrationTests
{
    [Fact]
    [Trait("Lane", "integration")]
    public void Load_QuarantinesCorruptDb_InsteadOfDeleting()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"usage-cache-{RealTime.NewGuid():N}");
        Directory.CreateDirectory(dir);
        var dbPath = Path.Combine(dir, "codex.db");
        File.WriteAllText(dbPath, "not-a-sqlite-db");

        var cache = new UsageReadCache(dir);
        var loaded = cache.Load("codex");

        Assert.Empty(loaded);
        Assert.False(File.Exists(dbPath));
        Assert.NotEmpty(Directory.GetFiles(dir, "codex.db.corrupt.*"));
    }

    [Fact, Trait("Lane", "integration")]
    public void A_version_1_file_is_migrated_in_place_and_keeps_its_rows()
    {
        using var saved = new UsageFixture();
        var db = Path.Combine(saved.Root, "claude-code.db");
        LedgerFileTests.Execute(db,
            "CREATE TABLE files (path TEXT NOT NULL PRIMARY KEY, offset INTEGER NOT NULL);" +
            "CREATE TABLE messages (path TEXT NOT NULL, id TEXT NOT NULL, at TEXT, model TEXT NOT NULL, input INTEGER NOT NULL, cache_read INTEGER NOT NULL, cache_write INTEGER NOT NULL, output INTEGER NOT NULL, PRIMARY KEY (path, id));" +
            "INSERT INTO files VALUES ('a.jsonl', 42);" +
            "INSERT INTO messages VALUES ('a.jsonl', 'm1', NULL, 'claude-sonnet-4-5', 10, 1, 2, 3);" +
            "PRAGMA user_version = 1;");
        var cache = new UsageReadCache(saved.Root);

        var state = Assert.Single(cache.Load("claude-code")).Value;

        Expect.Equal((42L, FileState.UnknownModel, -1L), (state.Offset, state.Model, state.Previous));
        Expect.Equal(new ModelTokens("claude-sonnet-4-5", 10, 1, 2, 3), Assert.Single(state.Messages).Value.Tokens);
        _ = Assert.Single(cache.Load("claude-code"));   // migrated once: the second load reads version 2
        Assert.Empty(Directory.GetFiles(saved.Root, "*.corrupt.*"));
    }

    /// <summary>The turn before the restart is rewritten in place at the same length, so a reader that starts from byte 0 would count the new numbers.</summary>
    [Fact, Trait("Lane", "integration")]
    public async Task A_restarted_codex_reader_resumes_with_the_model_and_running_total()
    {
        using var rollouts = new UsageFixture();
        using var saved = new UsageFixture();
        var ct = TestContext.Current.CancellationToken;
        var from = new DateTimeOffset(2026, 10, 17, 7, 0, 0, TimeSpan.Zero);
        const string Name = "2026/10/17/rollout-1.jsonl";
        var path = Path.Combine(rollouts.Root, Name);
        var first = UsageFixture.CodexTokens("2026-10-17T08:00:01.000Z", total: 110, input: 100, cached: 40, output: 10);
        rollouts.Write(Name, UsageFixture.CodexModel("2026-10-17T08:00:00.000Z", "gpt-5"), first);
        _ = await new CodexUsage(rollouts.Root, [], new UsageReadCache(saved.Root)).Between(from, from.AddDays(1), ct);

        var rewritten = UsageFixture.CodexTokens("2026-10-17T08:00:01.000Z", total: 110, input: 900, cached: 40, output: 10);
        Assert.Equal(first.Length, rewritten.Length);
        await File.WriteAllTextAsync(path, (await File.ReadAllTextAsync(path, ct)).Replace(first, rewritten, StringComparison.Ordinal), ct);
        await File.AppendAllLinesAsync(path,
            [first, UsageFixture.CodexTokens("2026-10-17T08:05:00.000Z", total: 200, input: 80, cached: 0, output: 10)], ct);   // the counted turn reported again, then a new one

        var used = await new CodexUsage(rollouts.Root, [], new UsageReadCache(saved.Root)).Between(from, from.AddDays(1), ct);

        Expect.Equal(new ModelTokens("gpt-5", Input: 60 + 80, CacheRead: 40, CacheWrite: 0, Output: 20), Assert.Single(used));
    }
}
