using Aw.Judge.Core.Ids;
using Aw.Judge.Core.Providers;
using Aw.Judge.Host;
using Aw.Judge.Infrastructure.Sqlite;
using Aw.Judge.Testing;
using Aw.Kernel.Data;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Judge.Tests.Decisions;

// Issue 4256: the decisions row keeps input_tokens, output_tokens, model and hook_call. Unknown is NULL in the file, never 0.
[Lane(TestLane.Integration)]
public sealed class UsageColumnsTests : IDisposable
{
    private const string Raw = "SELECT input_tokens, output_tokens, model, hook_call FROM decisions WHERE id = $id";

    private readonly TempStateDirectory _state = new();

    private static readonly HookCall _call = HookCall.From("s-1:4242:1795510634.123456");

    private string JudgeDirectory => Path.Combine(_state.Path, "judge");

    private async Task<object?[]> Columns(DecisionId id, CancellationToken ct)
    {
        await using var connection = (await new SqliteConnectionFactory(JudgeDatabase.OptionsFor(JudgeDirectory)).Open(ct)).Value;
        await using var command = connection.CreateCommand();
        command.CommandText = Raw;
        _ = command.Parameters.AddWithValue("$id", id.Value);
        await using var reader = await command.ExecuteReaderAsync(ct);
        Assert.True(await reader.ReadAsync(ct));
        return [.. Enumerable.Range(0, 4).Select(i => reader.IsDBNull(i) ? null : reader.GetValue(i))];
    }

    [Fact]
    public async Task Usage_and_the_hook_call_read_back_as_written()
    {
        var ct = TestContext.Current.CancellationToken;
        var log = _state.DecisionLog();
        var decision = A.Decision().Build() with { Usage = new ProviderUsage(1200, 34) { Model = "claude-haiku-5-5" }, HookCall = _call };

        Assert.True((await log.Record(decision, ct)).IsSuccess);

        var found = await log.Find(decision.Id, ct);
        Assert.True(found.IsSuccess);
        Assert.Equal(decision.Usage, found.Value.Usage);
        Assert.Equal(_call, found.Value.HookCall);
        Assert.Equal([1200L, 34L, "claude-haiku-5-5", _call.Value], await Columns(decision.Id, ct));
    }

    [Fact]
    public async Task Counts_without_a_model_keep_the_model_null()
    {
        var ct = TestContext.Current.CancellationToken;
        var log = _state.DecisionLog();
        var decision = A.Decision().Build() with { Usage = new ProviderUsage(0, 0) };

        _ = await log.Record(decision, ct);

        Assert.Equal(new ProviderUsage(0, 0), (await log.Find(decision.Id, ct)).Value.Usage);
        Assert.Equal([0L, 0L, null, null], await Columns(decision.Id, ct));
    }

    [Fact]
    public async Task No_usage_and_no_hook_call_are_null_in_the_file_never_0()
    {
        var ct = TestContext.Current.CancellationToken;
        var log = _state.DecisionLog();
        var decision = A.Decision().Build();

        _ = await log.Record(decision, ct);

        var found = (await log.Find(decision.Id, ct)).Value;
        Assert.Null(found.Usage);
        Assert.Null(found.HookCall);
        Assert.Equal([null, null, null, null], await Columns(decision.Id, ct));
    }

    [Fact]
    public async Task A_row_from_the_0006_schema_reads_back_with_usage_and_hook_call_unknown()
    {
        var ct = TestContext.Current.CancellationToken;
        _ = Directory.CreateDirectory(JudgeDirectory);
        var options = JudgeDatabase.OptionsFor(JudgeDirectory);
        var migrations = EmbeddedMigrations.Load(typeof(JudgeDatabase).Assembly, JudgeDatabase.ResourcePrefix).Value;
        var factory = new SqliteConnectionFactory(options);
        Assert.True((await new MigrationRunner(factory, new FakeTimeProvider()).Migrate([.. migrations.Take(6)], ct)).IsSuccess);
        await using (var connection = (await factory.Open(ct)).Value)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO decisions (id, ts, question, content_class, provider, confidence, reason_code, latency_ms, input_digest) " +
                "VALUES ('old', '2026-01-01T00:00:00.0000000Z', 'wake-gate', 'general', 'claude-cli', 0.9, 'model', 0, '0123456789abcdef')";
            _ = await command.ExecuteNonQueryAsync(ct);
        }

        var log = new SqliteDecisionLog(new JudgeDatabase(options, new FakeTimeProvider()), AwJson.CreateOptions(JudgeJsonContext.Default));
        var found = await log.Find(DecisionId.From("old"), ct);

        Assert.True(found.IsSuccess);
        Assert.Null(found.Value.Usage);
        Assert.Null(found.Value.HookCall);
        // why: the seventh migration, the one Take(6) left out, is the usage columns
        string[] expected =
        [
            "judge",
            "approved_at",
            "prompt_sort",
            "eval_labels",
            "decision_reasons",
            "decision_sent_images",
            "decision_usage",
        ];
        Assert.Equal(expected, migrations.Select(static m => m.Name), StringComparer.Ordinal);
    }

    public void Dispose() => _state.Dispose();
}
