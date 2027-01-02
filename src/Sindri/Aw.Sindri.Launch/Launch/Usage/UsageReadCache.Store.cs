using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Launch.Usage;

/// <content>The cache file itself: its schema, opening it, taking an older version to this one, and moving an unusable one aside.</content>
internal sealed partial class UsageReadCache
{
    private const int Version = 2;
    private const string Stamp = "PRAGMA user_version = 2";
    private const string Schema =
        "CREATE TABLE IF NOT EXISTS files (path TEXT NOT NULL PRIMARY KEY, offset INTEGER NOT NULL, " +
        "model TEXT NOT NULL DEFAULT 'unknown', previous INTEGER NOT NULL DEFAULT -1);" +
        "CREATE TABLE IF NOT EXISTS messages (path TEXT NOT NULL, id TEXT NOT NULL, at TEXT, model TEXT NOT NULL, " +
        "input INTEGER NOT NULL, cache_read INTEGER NOT NULL, cache_write INTEGER NOT NULL, output INTEGER NOT NULL, PRIMARY KEY (path, id));";

    // Version 2 keeps what a Codex rollout's earlier lines set: its model and its running total. Both belong to the file, not to one message.
    private const string FromVersion1 =
        "ALTER TABLE files ADD COLUMN model TEXT NOT NULL DEFAULT 'unknown';" +
        "ALTER TABLE files ADD COLUMN previous INTEGER NOT NULL DEFAULT -1;";

    private string PathOf(string reader) => Path.Combine(Directory, reader + ".db");

    private static SqliteConnection Open(string path, bool create)
    {
        if (create)
        {
            _ = System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        }

        var mode = create ? SqliteOpenMode.ReadWriteCreate : SqliteOpenMode.ReadWrite;
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());
        try
        {
            connection.Open();
            if (create)
            {
                _ = Run(connection, "PRAGMA journal_mode = WAL");
                _ = Run(connection, "PRAGMA synchronous = NORMAL");
            }

            var version = VersionOf(connection);
            if (version == 1)
            {
                version = Migrate(connection);
            }

            if (version == 0 && create)
            {
                _ = Run(connection, Schema + Stamp);
            }
            else if (version != Version)
            {
                throw new InvalidDataException(string.Create(
                    CultureInfo.InvariantCulture, $"The usage read cache {path} has version {version}, this build reads {Version}"));
            }

            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static int VersionOf(SqliteConnection connection) => Convert.ToInt32(Run(connection, "PRAGMA user_version"), CultureInfo.InvariantCulture);

    /// <summary>Takes a version 1 file to this version, rows kept. The version is read again under the write lock, so a second process can't add the columns twice.</summary>
    private static int Migrate(SqliteConnection connection)
    {
        _ = Run(connection, "BEGIN IMMEDIATE");   // a connection that is disposed before the commit rolls back
        if (VersionOf(connection) == 1)
        {
            _ = Run(connection, FromVersion1 + Stamp);
        }

        _ = Run(connection, "COMMIT");
        return VersionOf(connection);
    }

    // only string constants of this class reach it
#pragma warning disable CA2100
    private static object? Run(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
#pragma warning restore CA2100

    private static void Quarantine(string path)
    {
        var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
        foreach (var file in new[] { path, path + "-wal", path + "-shm" })
        {
            try
            {
                if (File.Exists(file))
                {
                    File.Move(file, $"{file}.corrupt.{stamp}", overwrite: true);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // a cache file that can't be moved is left; the reader goes on without it
            }
        }
    }
}
