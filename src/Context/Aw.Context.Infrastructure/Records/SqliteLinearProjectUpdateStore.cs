using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Infrastructure.Store;
using Aw.Kernel;
using Aw.Kernel.Data;
using Microsoft.Data.Sqlite;

namespace Aw.Context.Infrastructure.Records;

/// <summary>The project updates in context.db (migration 0038_linear_comments_and_project_updates): one row per update Linear confirmed, read newest first per project.</summary>
/// <param name="database">The context database.</param>
internal sealed class SqliteLinearProjectUpdateStore(ContextDatabase database) : ILinearProjectUpdateStore
{
    private const string Upsert =
        "INSERT INTO linear_project_update (id, project_id, health, body, author_id, created_at) VALUES (@id, @project, @health, @body, @author, @created) " +
        "ON CONFLICT (id) DO UPDATE SET project_id = excluded.project_id, health = excluded.health, body = excluded.body, author_id = excluded.author_id, created_at = excluded.created_at";

    private const string ByProject = "SELECT id, project_id, health, body, author_id, created_at FROM linear_project_update WHERE project_id = @project ORDER BY created_at DESC, id ASC LIMIT @limit";

    private static readonly IRowMapper<LinearProjectUpdateRow> _mapper = new Mapper(r => new LinearProjectUpdateRow(
        ExternalId.From(r.GetString(0)), ExternalId.From(r.GetString(1)), r.GetString(2), r.GetString(3), ExternalId.From(r.GetString(4)), SqliteRead.GetTimestamp(r, 5)));

    public async ValueTask<Result<Unit>> Put(LinearProjectUpdateRow update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        var writable = await database.Writable(cancellationToken).ConfigureAwait(false);
        if (writable.IsError)
        {
            return writable.Error;
        }

        var begun = await writable.Value.BeginSession(cancellationToken).ConfigureAwait(false);
        if (begun.IsError)
        {
            return ContextDatabase.Translate(begun.Error);
        }

        await using (begun.Value.ConfigureAwait(false))
        {
            var failure = await SqliteRecordStore.Exec(begun.Value, Upsert, c => c
                .Bind("@id", update.Id.Value).Bind("@project", update.ProjectId.Value).Bind("@health", update.Health)
                .Bind("@body", update.Body).Bind("@author", update.AuthorId.Value).Bind("@created", update.CreatedAt), cancellationToken).ConfigureAwait(false);
            if (failure is not null)
            {
                return failure;   // the session rolls back when it is disposed uncommitted
            }

            var committed = await begun.Value.Commit(cancellationToken).ConfigureAwait(false);
            database.RestrictFiles();
            return committed.IsError ? ContextDatabase.Translate(committed.Error) : Unit.Value;
        }
    }

    public async ValueTask<Result<IReadOnlyList<LinearProjectUpdateRow>>> ForProject(ExternalId projectId, int limit, CancellationToken cancellationToken)
    {
        var readable = await database.Readable(cancellationToken).ConfigureAwait(false);
        if (readable.IsError || readable.Value is not { } sessions)
        {
            return readable.IsError ? readable.Error : Results.Success<IReadOnlyList<LinearProjectUpdateRow>>([]);
        }

        var read = await sessions.BeginRead(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return ContextDatabase.Translate(read.Error);
        }

        await using (read.Value.ConfigureAwait(false))
        {
            var rows = await SqliteQueries.List(read.Value, new SqlStatement(ByProject, c => c.Bind("@project", projectId.Value).Bind("@limit", limit)), _mapper, cancellationToken).ConfigureAwait(false);
            return rows.IsError ? ContextDatabase.Translate(rows.Error) : rows;
        }
    }

    private sealed class Mapper(Func<SqliteDataReader, LinearProjectUpdateRow> map) : IRowMapper<LinearProjectUpdateRow>
    {
        public LinearProjectUpdateRow Map(SqliteDataReader reader) => map(reader);
    }
}
