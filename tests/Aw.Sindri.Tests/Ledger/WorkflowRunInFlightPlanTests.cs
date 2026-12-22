using Aw.Kernel.Data;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Workflow;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Ledger;

/// <summary>Cross-workflow in-flight run reads must use the partial index on in-flight rows instead of scanning append-only workflow_run with a temp B-tree.</summary>
public sealed class WorkflowRunInFlightPlanTests : IDisposable
{
    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    [Fact, Trait("Lane", "integration")]
    public async Task All_in_flight_runs_query_uses_the_partial_index_without_a_temp_b_tree()
    {
        var path = Path.Combine(_home.Path, "in-flight-plan.db");
        var runner = new MigrationRunner(new SqliteConnectionFactory(new SqliteOptions(path)), new FakeTimeProvider(), backupBeforeUpgrade: false);
        Assert.True((await runner.Migrate(LedgerDatabase.Migrations, TestContext.Current.CancellationToken)).IsSuccess);

        using var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + WorkflowRunSql.AllInFlight;
        using var reader = command.ExecuteReader();
        var plan = new List<string>();
        while (reader.Read())
        {
            plan.Add(reader.GetString(3));
        }

        var shown = string.Join("; ", plan);
        Assert.True(
            plan.Exists(static step => step.Contains("workflow_run_in_flight", StringComparison.Ordinal)),
            shown);
        Assert.DoesNotContain(plan, static step => step.Contains("TEMP B-TREE", StringComparison.Ordinal));
    }
}
