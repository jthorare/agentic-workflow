using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Timers;
using Aw.Sindri.Infrastructure.Ledger;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary><see cref="ICommandReceipts"/> over 'command_gate_receipts' in ledger.db.</summary>
internal sealed class SqliteCommandReceipts(LedgerDatabase database, TimeProvider clock) : ICommandReceipts
{
    private const string Insert =
        "INSERT OR IGNORE INTO command_gate_receipts (id, run_id, node_id, item_index, command_hash, command_text, cwd, status, started_at) " +
        "VALUES ($id, $run, $node, $item, $hash, $text, $cwd, 'started', $at)";

    private const string Where = " WHERE run_id = $run AND node_id = $node AND item_index = $item";

    private const string End = "UPDATE command_gate_receipts SET status = $status, exit_code = $exit, ended_at = $at" + Where + " AND status = 'started'";

    private const string Lose = "UPDATE command_gate_receipts SET status = 'unknown_interrupted', ended_at = $at" + Where + " AND status = 'started'";

    private const string LoseAll = "UPDATE command_gate_receipts SET status = 'unknown_interrupted', ended_at = $at WHERE status = 'started'";

    private const string Status = "SELECT status FROM command_gate_receipts" + Where;

    public ValueTask<Result<bool>> Begin(WorkflowRunId run, NodeId node, int itemIndex, string commandText, string cwd, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(commandText);
        ArgumentNullException.ThrowIfNull(cwd);
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(cwd + "\n" + commandText)));
        var id = "rcp_" + Guid.NewGuid().ToString("N");
        return RecipeSessions.Write(database, async ValueTask<Result<bool>> (session, token) =>
        {
            var statement = new SqlStatement(Insert, c => Key(c, run, node, itemIndex).Bind("$id", id).Bind("$hash", hash).Bind("$text", commandText).Bind("$cwd", cwd).Bind("$at", clock.GetUtcNow()));
            var inserted = await RecipeSessions.Execute(session, statement, token).ConfigureAwait(false);
            return inserted.IsError ? inserted.Error : inserted.Value > 0;
        }, cancellationToken);
    }

    public ValueTask<Result<Unit>> Finish(WorkflowRunId run, NodeId node, int itemIndex, string status, int? exitCode, CancellationToken cancellationToken) =>
        RecipeSessions.Write(database, async ValueTask<Result<Unit>> (session, token) =>
        {
            var statement = new SqlStatement(End, c => Key(c, run, node, itemIndex).Bind("$status", status).Bind("$exit", (long?)exitCode).Bind("$at", clock.GetUtcNow()));
            var changed = await RecipeSessions.Execute(session, statement, token).ConfigureAwait(false);
            return changed.IsError ? changed.Error : Unit.Value;
        }, cancellationToken);

    public ValueTask<Result<string?>> Interrupt(WorkflowRunId run, NodeId node, int itemIndex, CancellationToken cancellationToken) =>
        RecipeSessions.Write(database, async ValueTask<Result<string?>> (session, token) =>
        {
            var changed = await RecipeSessions.Execute(session, new SqlStatement(Lose, c => Key(c, run, node, itemIndex).Bind("$at", clock.GetUtcNow())), token).ConfigureAwait(false);
            if (changed.IsError)
            {
                return changed.Error;
            }

            var found = await RecipeSessions.First(session, new SqlStatement(Status, c => Key(c, run, node, itemIndex)), TextColumn.Instance, token).ConfigureAwait(false);
            return found.IsError ? found.Error : Results.Success(found.Value);
        }, cancellationToken);

    public ValueTask<Result<int>> InterruptAll(CancellationToken cancellationToken) =>
        RecipeSessions.Write(database, (session, token) => RecipeSessions.Execute(session, new SqlStatement(LoseAll, c => c.Bind("$at", clock.GetUtcNow())), token), cancellationToken);

    private static SqliteCommand Key(SqliteCommand command, WorkflowRunId run, NodeId node, int itemIndex) =>
        command.Bind("$run", run.Value).Bind("$node", node.Value).Bind("$item", itemIndex);

    private sealed class TextColumn : IRowMapper<string>
    {
        public static readonly TextColumn Instance = new();

        public string Map(SqliteDataReader reader) => reader.GetString(0);
    }
}
