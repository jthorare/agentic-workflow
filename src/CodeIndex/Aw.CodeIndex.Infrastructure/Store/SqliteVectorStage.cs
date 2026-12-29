using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.Kernel;
using Aw.Kernel.Data;
using Microsoft.Data.Sqlite;

namespace Aw.CodeIndex.Infrastructure.Store;

/// <summary>The vectors of an embed run in a small SQLite file beside the repo's index (issue 6335). It holds hashes and vectors, never a text.
/// Rows are only appended, and where a text's row is stays in memory: an index over hashes would write a page per vector at each commit.</summary>
internal sealed class SqliteVectorStage : IVectorStage
{
    private const string Schema = "CREATE TABLE IF NOT EXISTS vectors (id INTEGER PRIMARY KEY, model TEXT NOT NULL, hash TEXT NOT NULL, vector BLOB NOT NULL)";

    private const string SelectKeys = "SELECT id, model, hash FROM vectors ORDER BY id";

    private const string Select = "SELECT vector FROM vectors WHERE id = $id";

    private const string Insert = "INSERT INTO vectors(model, hash, vector) VALUES ($model, $hash, $vector) RETURNING id";

    private const string DeleteAll = "DELETE FROM vectors";

    private readonly string _path;
    private readonly SqliteConnection _connection;
    private readonly IAsyncDisposable _alone;

    // The row of each text; of two rows for one text the later counts.
    private readonly Dictionary<(string Model, string Hash), long> _rows;

    private SqliteVectorStage(string path, SqliteConnection connection, IAsyncDisposable alone, Dictionary<(string Model, string Hash), long> rows)
    {
        _path = path;
        _connection = connection;
        _alone = alone;
        _rows = rows;
    }

    /// <summary>Opens the file, or makes it; one that is damaged is deleted and made again, since all it holds can be made again.</summary>
    /// <param name="path">The file.</param>
    /// <param name="alone">The lock that keeps every other run out; the stage releases it, but only when the open succeeds.</param>
    /// <param name="cancellationToken">Cancels the open.</param>
    internal static async ValueTask<Result<SqliteVectorStage>> Open(string path, IAsyncDisposable alone, CancellationToken cancellationToken)
    {
        var opened = await TryOpen(path, alone, cancellationToken).ConfigureAwait(false);
        if (opened.IsSuccess || SqliteFailure.Passes(opened.Error))
        {
            return opened;
        }

        Delete(path);
        return await TryOpen(path, alone, cancellationToken).ConfigureAwait(false);
    }

    public ValueTask<Result<IReadOnlyDictionary<string, ReadOnlyMemory<float>>>> Find(string model, IReadOnlyList<string> hashes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hashes);
        return SqliteFailure.Guard("Reading the staged vectors", async () => Results.Success(await Read(model, hashes, cancellationToken).ConfigureAwait(false)));
    }

    public ValueTask<Result<Unit>> Add(IReadOnlyList<StagedVector> vectors, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(vectors);
        return SqliteFailure.Guard("Staging vectors", async () => await Write(vectors, cancellationToken).ConfigureAwait(false));
    }

    public ValueTask<Result<Unit>> Clear(CancellationToken cancellationToken)
        => SqliteFailure.Guard<Unit>("Clearing the staged vectors", async () =>
        {
            _ = await Sql.Run(_connection, DeleteAll, cancellationToken).ConfigureAwait(false);
            _rows.Clear();
            return Unit.Value;
        });

    public async ValueTask DisposeAsync()
    {
        try
        {
            await _connection.DisposeAsync().ConfigureAwait(false);
            if (_rows.Count == 0)
            {
                Delete(_path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // an empty file stays; the next run uses it
        }
        finally
        {
            await _alone.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static ValueTask<Result<SqliteVectorStage>> TryOpen(string path, IAsyncDisposable alone, CancellationToken cancellationToken)
        => SqliteFailure.Guard("Opening the staged vectors", async () =>
        {
            if (!File.Exists(path))
            {
                await IndexFiles.CreatePrivate(path).DisposeAsync().ConfigureAwait(false);
            }

            var opened = await new SqliteConnectionFactory(new SqliteOptions(path)).Open(cancellationToken).ConfigureAwait(false);
            if (opened.IsError)
            {
                return SqliteFailure.Translate(opened.Error, "Opening the staged vectors");
            }

            var ready = false;
            try
            {
                if (!string.Equals(await Sql.Scalar(opened.Value, "PRAGMA quick_check(1)", cancellationToken).ConfigureAwait(false) as string, "ok", StringComparison.Ordinal))
                {
                    throw new InvalidDataException("the file failed its integrity check");
                }

                // Rows are only appended, so a rollback journal holds a page or two, where a write-ahead log would write every vector twice.
                _ = await Sql.Scalar(opened.Value, "PRAGMA journal_mode = DELETE", cancellationToken).ConfigureAwait(false);
                _ = await Sql.Run(opened.Value, Schema, cancellationToken).ConfigureAwait(false);
                var stage = new SqliteVectorStage(path, opened.Value, alone, await ReadKeys(opened.Value, cancellationToken).ConfigureAwait(false));
                ready = true;
                return Results.Success(stage);
            }
            finally
            {
                if (!ready)
                {
                    await opened.Value.DisposeAsync().ConfigureAwait(false);
                }
            }
        });

    // The lock file stays: deleting it would let a second run lock a new one while this run still holds the old.
    internal static void Delete(string path)
    {
        IndexFiles.DeleteSidecars(path);
        File.Delete(path + "-journal");
        File.Delete(path);
    }

    private static async Task<Dictionary<(string Model, string Hash), long>> ReadKeys(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var rows = new Dictionary<(string Model, string Hash), long>();
        var command = Sql.Command(connection, SelectKeys);
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    rows[(reader.GetString(1), reader.GetString(2))] = reader.GetInt64(0);
                }
            }
        }

        return rows;
    }

    private async Task<IReadOnlyDictionary<string, ReadOnlyMemory<float>>> Read(string model, IReadOnlyList<string> hashes, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, ReadOnlyMemory<float>>(StringComparer.Ordinal);
        var select = Sql.Command(_connection, Select).With("$id", 0L);
        await using (select.ConfigureAwait(false))
        {
            foreach (var hash in hashes)
            {
                if (_rows.TryGetValue((model, hash), out var row) && !found.ContainsKey(hash))
                {
                    select.Parameters["$id"].Value = row;
                    found[hash] = await select.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is byte[] vector
                        ? VectorCodec.Decode(vector)
                        : throw new InvalidDataException("a staged vector is gone or not a blob");
                }
            }
        }

        return found;
    }

    private async Task<Result<Unit>> Write(IReadOnlyList<StagedVector> vectors, CancellationToken cancellationToken)
    {
        var added = new List<((string Model, string Hash) Text, long Row)>(vectors.Count);
        var transaction = (SqliteTransaction)await _connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var insert = new Stmt(_connection, transaction, Insert, "$model", "$hash", "$vector");
            await using (insert.ConfigureAwait(false))
            {
                foreach (var vector in vectors)
                {
                    var row = await insert.Set("$model", vector.Model).Set("$hash", vector.TextHash).Set("$vector", VectorCodec.Encode(vector.Vector.Span)).Insert(cancellationToken).ConfigureAwait(false);
                    added.Add(((vector.Model, vector.TextHash), row));
                }
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var (text, row) in added)
        {
            _rows[text] = row;
        }

        return Unit.Value;
    }
}
