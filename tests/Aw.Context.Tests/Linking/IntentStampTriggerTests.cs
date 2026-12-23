using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Context.Infrastructure.Intent;
using Aw.Context.Infrastructure.Store;
using Aw.Context.Tests.Map;
using Aw.Kernel;
using Aw.Kernel.Data;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Context.Tests.Linking;

/// <summary>Migration 0039: an update of intent_record moves stamp_intent only for the columns the layer reads (issue 5852; integration, a temp home).</summary>
public sealed partial class IntentStampTriggerTests : IDisposable
{
    private const string Record = "linear:issue/0e5a1b00-0000-4000-8000-000000000103";
    private const string Rows = "SELECT group_concat(row, ';') FROM (SELECT quote(key) || quote(source) || quote(version) || quote(title) || quote(aliases) || quote(fetched_at) || " +
        "quote(extracted_version) || quote(extraction_state) || quote(created_at) || quote(linked_map) AS row FROM intent_record UNION ALL " +
        "SELECT quote(record) || quote(target) || quote(rule) || quote(confidence) || quote(span_hash) || quote(synced_at) FROM intent_link) ";
    private const string Stamp = "SELECT CAST(seq AS TEXT) FROM stamp_intent";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly TempHome _home = new();
    private readonly ContextStoreSettings _settings;

    public IntentStampTriggerTests()
    {
        _settings = SettingsFromEnvironment.Read(_home.Environment);
        _ = Directory.CreateDirectory(_settings.Home);
    }

    public void Dispose() => _home.Dispose();

    [GeneratedRegex("UPDATE OF (?<columns>[a-z_, ]+) ON intent_record", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UpdateOf { get; }

    [Theory, Trait("Lane", "integration")]
    [InlineData("key", "'linear:issue/other'", true)]
    [InlineData("source", "'onyx'", true)]
    [InlineData("version", "'v2'", true)]
    [InlineData("title", "'Renamed'", true)]
    [InlineData("aliases", "'SPL-1'", true)]
    [InlineData("created_at", "'2026-01-01T00:00:00Z'", true)]
    [InlineData("fetched_at", "'2026-01-02T00:00:00Z'", true)]
    [InlineData("linked_map", "7", false)]
    [InlineData("extraction_state", "'done'", false)]
    [InlineData("extracted_version", "'v1'", false)]
    public async Task An_update_moves_the_stamp_only_for_a_column_the_layer_reads(string column, string value, bool moves)
    {
        await Migrated(39);
        await Execute(Insert);
        var before = await Scalar(Stamp);

        await Execute("UPDATE intent_record SET " + column + " = " + value);

        Assert.Equal(moves, !string.Equals(before, await Scalar(Stamp), StringComparison.Ordinal));
    }

    // The guard: a column added to the table or to the layer's read must be put in the trigger or named here as one no view reads.
    [Fact, Trait("Lane", "integration")]
    public async Task The_trigger_lists_every_column_the_layer_reads_and_every_other_column_is_bookkeeping()
    {
        await Migrated(ContextDatabase.Migrations.Count);

        var listed = UpdateOf.Match(await Scalar("SELECT sql FROM sqlite_master WHERE name = 'intent_record_stamp_au'")).Groups["columns"].Value.Split(", ").Order(StringComparer.Ordinal).ToArray();
        var read = IntentSql.Records["SELECT ".Length..IntentSql.Records.IndexOf(" FROM", StringComparison.Ordinal)].Split(", ").Order(StringComparer.Ordinal).ToArray();
        var table = (await Scalar("SELECT group_concat(name, ',') FROM pragma_table_info('intent_record')")).Split(',');

        Assert.Equal(read, listed, StringComparer.Ordinal);
        Assert.Equal(["extracted_version", "extraction_state", "linked_map"], table.Except(listed, StringComparer.Ordinal).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_v38_store_with_rows_keeps_them_and_the_stamp_and_the_previous_build_refuses_it_until_the_step_is_undone()
    {
        await Migrated(38);
        await Execute(Insert);
        await Execute("INSERT INTO intent_link (record, target, rule, confidence, span_hash, synced_at) VALUES ('" + Record + "', 'feature:a', 'name', 0.5, 'ab', '2026-12-23T09:00:00Z')");
        var (rows, stamp) = (await Scalar(Rows), await Scalar(Stamp));

        await Migrated(39);
        await Migrated(39);
        var script = ContextDatabase.Migrations[38];
        await Execute(script.Sql);   // the script itself is safe to run again

        Assert.Equal("0039", script.Version.ToString("D4", CultureInfo.InvariantCulture));
        Assert.Equal((rows, stamp), (await Scalar(Rows), await Scalar(Stamp)));
        Task<Result<MigrationReport>> Previous() => new MigrationRunner(Connections(), new FakeTimeProvider(), backupBeforeUpgrade: false).Migrate([.. ContextDatabase.Migrations.Take(38)], Ct).AsTask();
        Assert.Equal(DataErrors.MigrationUnknown.Code, (await Previous()).Error.Code);

        await Execute("DROP TRIGGER intent_record_stamp_au; CREATE TRIGGER intent_record_stamp_au AFTER UPDATE ON intent_record BEGIN UPDATE stamp_intent SET seq = seq + 1 WHERE id = 1; END; " +
            "DELETE FROM schema_version WHERE version = 39");
        Assert.True((await Previous()).IsSuccess);
    }

    private const string Insert = "INSERT INTO intent_record (key, source, version, title, aliases, fetched_at, extraction_state) VALUES ('" + Record + "', 'linear', 'v1', 'Title', '', '2026-12-23T09:00:00Z', 'queued')";

    private SqliteConnectionFactory Connections() => new(new SqliteOptions(_settings.DatabasePath));

    private async Task Migrated(int version) =>
        Assert.True((await new MigrationRunner(Connections(), new FakeTimeProvider()).Migrate(ContextDatabase.Migrations, Ct, targetVersion: version)).IsSuccess);

    private async Task Execute(string sql)
    {
        await using var connection = new SqliteConnection("Data Source=" + _settings.DatabasePath + ";Pooling=False");
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        _ = await command.ExecuteNonQueryAsync(Ct);
    }

    private async Task<string> Scalar(string sql)
    {
        await using var connection = new SqliteConnection("Data Source=" + _settings.DatabasePath + ";Pooling=False");
        await connection.OpenAsync(Ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (string)(await command.ExecuteScalarAsync(Ct))!;
    }
}
