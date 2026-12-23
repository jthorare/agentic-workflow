using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Infrastructure.Views;

/// <summary>
/// The queries' read side of views.db (read sessions only: busy_timeout and query_only). It never creates the file: a
/// missing views.db has no state, no rows and no error (doctor and queries before the first start).
/// </summary>
internal sealed class SqliteViewReader(ViewsDatabase database, JsonSerializerOptions options) : IViewReader
{
    /// <summary>The mark of a view with no rows, the one <see cref="ViewTable.SelectMark"/> gives an empty table.</summary>
    private const string EmptyMark = "0:0";

    public async ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
        where TRow : class =>
        database.Exists
            ? await Read(view, Results.Success<TRow?>(value: null), rows => rows.Get<TRow>(view, key, cancellationToken), cancellationToken).ConfigureAwait(false)
            : Results.Success<TRow?>(value: null);

    public async ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
        where TRow : class
    {
        if (!database.Exists)
        {
            return new ViewRowSnapshot<TRow>(Row: null, State: null);
        }

        var read = await database.Sessions.BeginRead(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return ViewsDatabase.Translate(read.Error);
        }

        await using (read.Value.ConfigureAwait(false))
        {
            var present = await Ready(read.Value, ViewSql.Table(view)?.Name, cancellationToken).ConfigureAwait(false);
            if (present.IsError || !present.Value)
            {
                return present.IsError ? ViewsDatabase.Translate(present.Error) : new ViewRowSnapshot<TRow>(Row: null, State: null);
            }

            var state = await ReadState(read.Value, cancellationToken).ConfigureAwait(false);
            if (state.IsError)
            {
                return state.Error;
            }

            var row = await new SqliteViewRows(read.Value, 0, options).Get<TRow>(view, key, cancellationToken).ConfigureAwait(false);
            return row.IsError ? row.Error : new ViewRowSnapshot<TRow>(row.Value, state.Value);
        }
    }

    public async ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
        where TRow : class =>
        database.Exists
            ? await Read(view, Results.Success<IReadOnlyList<TRow>>([]), rows => rows.List<TRow>(view, cancellationToken), cancellationToken).ConfigureAwait(false)
            : Results.Success<IReadOnlyList<TRow>>([]);

    public async ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
        where TRow : class =>
        database.Exists
            ? await Read(view, Results.Success<IReadOnlyList<TRow>>([]), rows => rows.Range<TRow>(view, afterKey, beforeKey, max, cancellationToken), cancellationToken).ConfigureAwait(false)
            : Results.Success<IReadOnlyList<TRow>>([]);

    public async ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
        where TRow : class =>
        database.Exists
            ? await Read(view, Results.Success<IReadOnlyList<TRow>>([]), rows => rows.RangeDescending<TRow>(view, afterKey, beforeKey, max, cancellationToken), cancellationToken).ConfigureAwait(false)
            : Results.Success<IReadOnlyList<TRow>>([]);

    public async ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
        where TRow : class =>
        database.Exists
            ? await Read(view, Results.Success<IReadOnlyList<TRow>>([]), rows => rows.Where<TRow>(view, column, value, cancellationToken), cancellationToken).ConfigureAwait(false)
            : Results.Success<IReadOnlyList<TRow>>([]);

    public async ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) =>
        database.Exists
            ? await Read(view, Results.Success(EmptyMark), rows => rows.Mark(view, cancellationToken), cancellationToken).ConfigureAwait(false)
            : Results.Success(EmptyMark);

    public async ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken)
    {
        if (!database.Exists)
        {
            return Results.Success<ProjectorState?>(value: null);
        }

        var read = await database.Sessions.BeginRead(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return ViewsDatabase.Translate(read.Error);
        }

        await using (read.Value.ConfigureAwait(false))
        {
            var present = await Ready(read.Value, ViewSql.StateTable, cancellationToken).ConfigureAwait(false);
            return present.IsError || !present.Value
                ? present.IsError ? ViewsDatabase.Translate(present.Error) : Results.Success<ProjectorState?>(value: null)
                : await ReadState(read.Value, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async ValueTask<Result<ProjectorState?>> ReadState(ISqliteSession session, CancellationToken cancellationToken)
    {
        var state = await SqliteQueries.List(session, new SqlStatement(ViewSql.SelectState), ProjectorStateMapper.Instance, cancellationToken)
            .ConfigureAwait(false);
        return state.IsError ? ViewsDatabase.Translate(state.Error) : Results.Success(state.Value.Count == 0 ? null : state.Value[0]);
    }

    private static async ValueTask<Result<bool>> HasTable(ISqliteSession session, string name, CancellationToken cancellationToken) =>
        await SqliteQueries.Exists(session, new SqlStatement(ViewSql.TableExists, c => c.Bind("$name", name)), cancellationToken).ConfigureAwait(false);

    /// <summary>True when views.db is fully migrated and <paramref name="table"/> (when given) exists.</summary>
    private static async ValueTask<Result<bool>> Ready(ISqliteSession session, string? table, CancellationToken cancellationToken)
    {
        var migrated = await Migrated(session, cancellationToken).ConfigureAwait(false);
        return migrated.IsError || !migrated.Value || table is null ? migrated : await HasTable(session, table, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// True once every migration this build ships is applied. The projector applies them one transaction each, so a reader that arrives while views.db is being created sees a table
    /// (view_launches, migration 5) without the columns a later migration adds (reason, migration 15): its query would throw SQLITE_ERROR, which no store maps (#2881).
    /// A file with more migrations than this build ships (a newer build wrote it) counts as migrated, as before.
    /// </summary>
    private static async ValueTask<Result<bool>> Migrated(ISqliteSession session, CancellationToken cancellationToken)
    {
        var present = await HasTable(session, ViewSql.VersionTable, cancellationToken).ConfigureAwait(false);
        if (present.IsError || !present.Value)
        {
            return present;
        }

        return await SqliteQueries.Exists(session, new SqlStatement(ViewSql.AllApplied, c => c.Bind("$count", ViewsDatabase.Migrations.Count)), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Runs <paramref name="query"/>; <paramref name="empty"/> when the file exists but the view's table doesn't yet (the projector's migration hasn't committed).</summary>
    private async ValueTask<Result<T>> Read<T>(string view, Result<T> empty, Func<SqliteViewRows, ValueTask<Result<T>>> query, CancellationToken cancellationToken)
    {
        var read = await database.Sessions.BeginRead(cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return ViewsDatabase.Translate(read.Error);
        }

        await using (read.Value.ConfigureAwait(false))
        {
            var present = await Ready(read.Value, ViewSql.Table(view)?.Name, cancellationToken).ConfigureAwait(false);
            if (present.IsError || !present.Value)
            {
                return present.IsError ? ViewsDatabase.Translate(present.Error) : empty;
            }

            return await query(new SqliteViewRows(read.Value, 0, options)).ConfigureAwait(false);
        }
    }
}
