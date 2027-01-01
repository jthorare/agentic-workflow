using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Infrastructure.Store;
using Aw.CodeIndex.Testing;
using Microsoft.Data.Sqlite;

namespace Aw.CodeIndex.Tests.Build;

// A run that stops, and what comes in between its requests to the model (32 texts each).
public sealed partial class EmbedRunFilesTests
{
    private string Vectors => Path.Combine(_root, "fixture.vectors");

    [Fact]
    public async Task A_stop_after_the_second_request_keeps_both_and_the_next_run_makes_only_the_rest()
    {
        await PublishPending(Store(), 100);
        var first = new FakeEmbedder();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Embed(Store(), new HookedEmbedder(first, n => n == 3 ? stop.CancelAsync() : Task.CompletedTask), stop.Token));
        var second = new FakeEmbedder();
        var response = await Embed(Store(), second, Token);

        Assert.Equal([32, 32], first.Batches.Select(static b => b.Count));
        Assert.Equal(36, second.Batches.Sum(static b => b.Count));
        Assert.Equal((100, 100, LayerState.Ok), (response.Embedded, response.Made, response.Embeddings));
    }

    [Fact]
    public async Task Vectors_a_stopped_run_made_with_another_digest_of_the_model_are_not_used()
    {
        await PublishPending(Store(), 100);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Embed(Store(), new HookedEmbedder(new FakeEmbedder(), n => n == 3 ? stop.CancelAsync() : Task.CompletedTask, "model@old"), stop.Token));
        var second = new FakeEmbedder();
        _ = await Embed(Store(), new HookedEmbedder(second, static _ => Task.CompletedTask, "model@new"), Token);

        Assert.Equal(100, second.Batches.Sum(static b => b.Count));
    }

    [Fact]
    public async Task A_model_that_fails_part_way_gets_no_text_twice()
    {
        await PublishPending(Store(), 100);
        var failing = new FakeEmbedder { FailEmbedAfter = (2, CodeIndexErrors.EmbeddingServerFailed.With("went away")) };

        var broken = await Embed(Store(), failing, Token);
        var second = new FakeEmbedder();
        var response = await Embed(Store(), second, Token);

        Assert.Equal((64, LayerState.Unavailable), (broken.Embedded, broken.Embeddings));
        Assert.Equal(36, second.Batches.Sum(static b => b.Count));
        Assert.Equal((64, 36, LayerState.Ok), (response.Carried, response.Made, response.Embeddings));
    }

    [Fact]
    public async Task A_build_between_two_requests_does_not_wait_and_loses_nothing()
    {
        var store = Store();
        await PublishPending(store, 100);
        var embedder = new FakeEmbedder();

        var response = await Embed(store, new HookedEmbedder(embedder, n => n == 2 ? BuildNewFile(store) : Task.CompletedTask), Token);

        // 100 old texts, and the 10 of the file the build added
        Assert.Equal((110, 110, LayerState.Ok), (response.Embedded, response.Embeddable, response.Embeddings));
        Assert.Equal(110, embedder.Batches.Sum(static b => b.Count));
    }

    [Fact]
    public async Task A_run_whose_publish_finds_the_index_locked_keeps_its_vectors()
    {
        var locks = new FakeRepoIndexLock();
        var store = new SqliteIndexStore(_root, _time, locks);
        await PublishPending(store, 40);
        var first = new FakeEmbedder();
        IAsyncDisposable? held = null;

        var refused = await TryEmbed(store, new HookedEmbedder(first, async n => held ??= n == 2 ? (await locks.Take(_repo, TimeSpan.Zero, Token)).Value : null), Token);
        await held!.DisposeAsync();
        var second = new FakeEmbedder();
        var response = await Embed(store, second, Token);

        Assert.Equal(CodeIndexErrors.IndexBusy.Code, refused.Error.Code);
        Assert.Equal(40, first.Batches.Sum(static b => b.Count));
        Assert.Empty(second.Batches);
        Assert.Equal((40, LayerState.Ok), (response.Embedded, response.Embeddings));
    }

    // The header still reads, so only the reads after it meet the damage.
    [Fact]
    public async Task An_index_with_a_damaged_table_is_one_that_is_not_built_yet()
    {
        await PublishPending(Store(), 600);
        var live = Path.Combine(_root, $"fixture.{(await File.ReadAllTextAsync(Path.Combine(_root, "fixture.current"), Token)).Trim()}.db");
        await DamageBodies(live);

        var refused = await TryEmbed(Store(), new FakeEmbedder(), Token);

        Assert.Equal(CodeIndexErrors.IndexNotBuilt.Code, refused.Error.Code);
    }

    [Fact]
    public async Task A_long_run_publishes_what_it_has_each_interval()
    {
        var store = Store();
        await PublishPending(store, CodeIndexRules.EmbedPageSize + 32);
        var copies = 0;
        store.BuildFileCopied = _ => copies++;

        var response = await Embed(store, new HookedEmbedder(new FakeEmbedder(), n => Pass(n == 5)), Token);

        Assert.Equal(2, copies);
        Assert.Equal((0, CodeIndexRules.EmbedPageSize + 32, LayerState.Ok), (response.Carried, response.Made, response.Embeddings));
    }

    [Fact]
    public async Task The_vectors_file_is_private_while_a_run_goes_on_and_gone_after_it()
    {
        await PublishPending(Store(), 40);
        var seen = default(UnixFileMode);

        _ = await Embed(Store(), new HookedEmbedder(new FakeEmbedder(), n =>
        {
            seen = n == 2 && !OperatingSystem.IsWindows() ? File.GetUnixFileMode(Vectors) : seen;
            return Task.CompletedTask;
        }), Token);

        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, seen);
        }

        Assert.Empty(Directory.GetFiles(_root, "fixture.vectors").Concat(Directory.GetFiles(_root, "fixture.vectors-*")));
    }

    [Fact]
    public async Task A_damaged_vectors_file_is_made_again()
    {
        await PublishPending(Store(), 40);
        await File.WriteAllBytesAsync(Vectors, [.. Enumerable.Repeat((byte)'x', 8192)], Token);

        var response = await Embed(Store(), new FakeEmbedder(), Token);

        Assert.Equal((40, LayerState.Ok), (response.Embedded, response.Embeddings));
    }

    [Fact]
    public async Task Vectors_nobody_wrote_to_for_7_days_go_with_a_sweep_of_any_repo_and_younger_ones_stay()
    {
        var store = Store();
        await PublishPending(store, 1);
        var gone = Path.Combine(_root, "left.vectors");
        await File.WriteAllTextAsync(gone, "x", Token);
        await File.WriteAllTextAsync(Vectors, "x", Token);
        File.SetLastWriteTimeUtc(gone, _now.UtcDateTime.AddDays(-8));
        File.SetLastWriteTimeUtc(Vectors, _now.UtcDateTime.AddDays(-6));

        _ = await store.Sweep(_repo, Token);

        Assert.False(File.Exists(gone));
        Assert.True(File.Exists(Vectors));
    }

    // Overwrites the first page of the table with the texts.
    private static async Task DamageBodies(string path)
    {
        long page, size;
        await using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
        {
            await connection.OpenAsync(Token);
            page = await Number(connection, "SELECT rootpage FROM sqlite_master WHERE name = 'bodies'");
            size = await Number(connection, "PRAGMA page_size");
        }

        await using var file = new FileStream(path, FileMode.Open, FileAccess.Write);
        file.Position = (page - 1) * size;
        await file.WriteAsync(Enumerable.Repeat((byte)'x', (int)size).ToArray(), Token);
    }

    private static async Task<long> Number(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)(await command.ExecuteScalarAsync(Token))!;
    }

    private Task Pass(bool now)
    {
        if (now)
        {
            _time.Advance(CodeIndexRules.EmbedPublishInterval);
        }

        return Task.CompletedTask;
    }

    // As a build after a merge does it: one more file, and the publish.
    private async Task BuildNewFile(SqliteIndexStore store)
    {
        _time.Advance(TimeSpan.FromMilliseconds(1));
        await using var build = (await store.BeginBuild(_repo, incremental: true, Token)).Value;
        Assert.True((await build.WriteFiles([FileOf("src/New.cs", [.. Enumerable.Range(500, 10)])], Token)).IsSuccess);
        Assert.True((await build.Publish(build.Previous!.Meta, Token)).IsSuccess);
        _time.Advance(TimeSpan.FromMilliseconds(1));
    }
}
