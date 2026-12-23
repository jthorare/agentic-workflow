using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Timers;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Ledger;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary><see cref="IWorkflowTimers"/> over 'scheduled_timers' in ledger.db.</summary>
internal sealed class SqliteWorkflowTimers(LedgerDatabase database, TimeProvider clock) : IWorkflowTimers
{
    private const string Insert =
        "INSERT OR IGNORE INTO scheduled_timers (id, run_id, node_id, item_index, idem_key, note, fire_at, state, launch_id, armed_by, created_at) " +
        "VALUES ($id, $run, $node, $item, $key, $note, $fire, $state, $launch, $by, $at)";

    private const string Columns = "SELECT id, run_id, node_id, item_index, idem_key, note, fire_at, state, launch_id, armed_by FROM scheduled_timers";

    private const string ById = Columns + " WHERE id = $id";

    private const string ByRun = Columns + " WHERE run_id = $run ORDER BY created_at, id";

    private const string Move = "UPDATE scheduled_timers SET state = $state, detail = $detail WHERE id = $id";

    private const string ArmedFor = "SELECT EXISTS (SELECT 1 FROM scheduled_timers WHERE launch_id = $launch AND state = 'armed')";

    public ValueTask<Result<WorkflowTimer>> Add(WorkflowTimer timer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(timer);
        var scrubbed = Redactor.Default.Scrub(timer.Note);
        var note = scrubbed.IsBlocked ? "(note hidden: it looked like a secret)" : scrubbed.Text;
        return RecipeSessions.Write(database, async ValueTask<Result<WorkflowTimer>> (session, token) =>
        {
            var statement = new SqlStatement(Insert, c => c.Bind("$id", timer.Id.Value).Bind("$run", timer.Run.Value).Bind("$node", timer.Node.Value).Bind("$item", timer.ItemIndex)
                .Bind("$key", timer.Key).Bind("$note", note).Bind("$fire", timer.FireAt).Bind("$state", timer.State).Bind("$launch", timer.Launch.Value)
                .Bind("$by", timer.ArmedBy).Bind("$at", clock.GetUtcNow()));
            var inserted = await RecipeSessions.Execute(session, statement, token).ConfigureAwait(false);
            if (inserted.IsError)
            {
                return inserted.Error;
            }

            var stored = await RecipeSessions.First(session, new SqlStatement(ById, c => c.Bind("$id", timer.Id.Value)), Row.Instance, token).ConfigureAwait(false);
            return stored.IsError ? stored.Error : stored.Value is { } found ? found : SindriErrors.LedgerUnavailable.With(string.Create(CultureInfo.InvariantCulture, $"the timer '{timer.Id}' was not stored"));
        }, cancellationToken);
    }

    public ValueTask<Result<WorkflowTimer?>> Get(WorkflowTimerId id, CancellationToken cancellationToken) =>
        RecipeSessions.Read(database, LedgerDatabase.ReceiptsAndTimersVersion, empty: null,
            (session, token) => RecipeSessions.First(session, new SqlStatement(ById, c => c.Bind("$id", id.Value)), Row.Instance, token), cancellationToken);

    public ValueTask<Result<IReadOnlyList<WorkflowTimer>>> OfRun(WorkflowRunId run, CancellationToken cancellationToken) =>
        RecipeSessions.Read(database, LedgerDatabase.ReceiptsAndTimersVersion, empty: [],
            (session, token) => RecipeSessions.List(session, new SqlStatement(ByRun, c => c.Bind("$run", run.Value)), Row.Instance, token), cancellationToken);

    public ValueTask<Result<Unit>> SetState(WorkflowTimerId id, string state, string? detail, CancellationToken cancellationToken) =>
        RecipeSessions.Write(database, async ValueTask<Result<Unit>> (session, token) =>
        {
            var changed = await RecipeSessions.Execute(session, new SqlStatement(Move, c => c.Bind("$id", id.Value).Bind("$state", state).Bind("$detail", detail)), token).ConfigureAwait(false);
            return changed.IsError ? changed.Error : Unit.Value;
        }, cancellationToken);

    public ValueTask<Result<bool>> IsArmedFor(LaunchId launch, CancellationToken cancellationToken) =>
        RecipeSessions.Read(database, LedgerDatabase.ReceiptsAndTimersVersion, empty: false,
            (session, token) => RecipeSessions.Exists(session, new SqlStatement(ArmedFor, c => c.Bind("$launch", launch.Value)), token), cancellationToken);

    private sealed class Row : IRowMapper<WorkflowTimer>
    {
        public static readonly Row Instance = new();

        public WorkflowTimer Map(SqliteDataReader reader) => new()
        {
            Id = WorkflowTimerId.From(reader.GetString(0)),
            Run = WorkflowRunId.From(reader.GetString(1)),
            Node = NodeId.From(reader.GetString(2)),
            ItemIndex = reader.GetInt32(3),
            Key = reader.GetString(4),
            Note = reader.GetString(5),
            FireAt = DateTimeOffset.Parse(reader.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            State = reader.GetString(7),
            Launch = LaunchId.From(reader.GetString(8)),
            ArmedBy = reader.GetString(9),
        };
    }
}
