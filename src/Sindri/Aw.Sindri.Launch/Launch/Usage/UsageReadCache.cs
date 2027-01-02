using System.Globalization;
using Aw.Kernel.Data;
using Aw.Sindri.Core.Launches;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Launch.Usage;

/// <summary>
/// Keeps a usage reader's per-transcript read state on disk (#3420), so a restarted serve resumes each transcript where the last run stopped
/// instead of reading today's files from byte 0. One SQLite file per reader, 'directory/reader.db'. A file of version 1 is migrated in place
/// and keeps its rows. It is a cache: a file of a newer version, or one that can't be read, is moved to '.corrupt.&lt;time&gt;' and the reader starts empty; it never stops a read.
/// </summary>
/// <param name="directory">The directory the state files live in.</param>
internal sealed partial class UsageReadCache(string directory)
{
    /// <summary>The directory the state files live in.</summary>
    public string Directory { get; } = directory;

    /// <summary>How many times <see cref="Save"/> wrote to the file.</summary>
    public int Writes { get; private set; }

    /// <summary>The saved state of <paramref name="reader"/>, per transcript path.</summary>
    /// <param name="reader">The reader's name.</param>
    /// <returns>The saved states; empty when there are none, or when the file was unusable (it is moved aside then).</returns>
    public IReadOnlyDictionary<string, FileState> Load(string reader)
    {
        ArgumentException.ThrowIfNullOrEmpty(reader);
        var path = PathOf(reader);
        var states = new Dictionary<string, FileState>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            return states;
        }

        try
        {
            using var connection = Open(path, create: false);
            ReadFiles(connection, states);
            ReadMessages(connection, states);
            return states;
        }
        catch (Exception e) when (e is SqliteException or InvalidDataException or FormatException or OverflowException or IOException or UnauthorizedAccessException)
        {
            Quarantine(path);
            return new Dictionary<string, FileState>(StringComparer.Ordinal);
        }
    }

    /// <summary>On a reader's first call after a start, takes up the read state the last run saved.</summary>
    /// <param name="cache">The cache, or null for a reader that keeps its state in memory only.</param>
    /// <param name="reader">The reader's name.</param>
    /// <param name="files">The reader's state per transcript path; filled when it is empty.</param>
    public static void Resume(UsageReadCache? cache, string reader, Dictionary<string, FileState> files)
    {
        if (files.Count != 0 || cache is null)
        {
            return;
        }

        foreach (var (path, saved) in cache.Load(reader))
        {
            files[path] = saved;
        }
    }

    /// <summary>Saves what changed; a save that fails keeps the state in memory and writes it whole on the next pass (the cache file was moved aside by then).</summary>
    /// <param name="cache">The cache, or null: then nothing is saved, so nothing may pile up in the changed ids either.</param>
    /// <param name="reader">The reader's name.</param>
    /// <param name="files">The reader's state per transcript path.</param>
    public static void Persist(UsageReadCache? cache, string reader, Dictionary<string, FileState> files)
    {
        try
        {
            cache?.Save(reader, files);
            foreach (var state in files.Values)
            {
                state.MarkSaved();
            }
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            foreach (var state in files.Values)
            {
                state.MarkUnsaved();
            }
        }
    }

    /// <summary>Writes what changed: for each transcript marked dirty only the messages added or changed since the last save (the whole transcript when it is new or was read again from byte 0), and the removal of the ones no longer in <paramref name="files"/>. Nothing is written when nothing changed.</summary>
    /// <param name="reader">The reader's name.</param>
    /// <param name="files">The state per transcript path.</param>
    /// <remarks>A failure that is not a SQLite one (an <see cref="IOException"/>) leaves the file as it is and the exception reaches the caller, which writes every transcript whole on the next pass: one full rewrite.</remarks>
    /// <exception cref="InvalidDataException">The file was unusable (unreadable, or a newer version); it has been moved aside and the caller should write everything again.</exception>
    public void Save(string reader, IReadOnlyDictionary<string, FileState> files)
    {
        ArgumentException.ThrowIfNullOrEmpty(reader);
        ArgumentNullException.ThrowIfNull(files);
        var path = PathOf(reader);
        try
        {
            using var connection = Open(path, create: true);
            var saved = SavedPaths(connection);
            var gone = saved.Where(p => !files.ContainsKey(p)).ToList();
            var dirty = files.Where(static f => f.Value.Dirty).ToList();
            if (gone.Count == 0 && dirty.Count == 0)
            {
                return;
            }

            using var transaction = connection.BeginTransaction();
            foreach (var removed in gone)
            {
                Forget(connection, transaction, removed);
            }

            foreach (var (file, state) in dirty)
            {
                SaveOne(connection, transaction, file, state, whole: state.Rewrite || !saved.Contains(file));
            }

            transaction.Commit();
            Writes++;
        }
        catch (Exception e) when (e is SqliteException or InvalidDataException)   // corrupt file is quarantined, not deleted
        {
            Quarantine(path);
            throw new InvalidDataException($"The usage read cache {path} could not be written", e);
        }
    }

    // A transcript new to the cache, or read again from byte 0, is written whole; any other only gets its new rows.
    private static void SaveOne(SqliteConnection connection, SqliteTransaction transaction, string file, FileState state, bool whole)
    {
        if (whole)
        {
            Forget(connection, transaction, file);
            Write(connection, transaction, file, state);
        }
        else
        {
            Append(connection, transaction, file, state);
        }
    }

    private static void ReadFiles(SqliteConnection connection, Dictionary<string, FileState> states)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT path, offset, model, previous FROM files";
        using var rows = command.ExecuteReader();
        while (rows.Read())
        {
            states[rows.GetString(0)] = new FileState { Offset = rows.GetInt64(1), Model = rows.GetString(2), Previous = rows.GetInt64(3) };
        }
    }

    private static void ReadMessages(SqliteConnection connection, Dictionary<string, FileState> states)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT path, id, at, model, input, cache_read, cache_write, output FROM messages";
        using var rows = command.ExecuteReader();
        while (rows.Read())
        {
            if (states.TryGetValue(rows.GetString(0), out var state))
            {
                DateTimeOffset? at = rows.IsDBNull(2) ? null : DateTimeOffset.Parse(rows.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
                state.Messages[rows.GetString(1)] = (at, new ModelTokens(rows.GetString(3), rows.GetInt64(4), rows.GetInt64(5), rows.GetInt64(6), rows.GetInt64(7)));
            }
        }
    }

    private static HashSet<string> SavedPaths(SqliteConnection connection)
    {
        var paths = new HashSet<string>(StringComparer.Ordinal);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT path FROM files";
        using var rows = command.ExecuteReader();
        while (rows.Read())
        {
            paths.Add(rows.GetString(0));
        }

        return paths;
    }

#pragma warning disable CA2100 // two string constants
    private static void Forget(SqliteConnection connection, SqliteTransaction transaction, string file)
    {
        foreach (var table in new[] { "DELETE FROM messages WHERE path = $path", "DELETE FROM files WHERE path = $path" })
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = table;
            _ = command.Bind("$path", file);
            _ = command.ExecuteNonQuery();
        }
    }
#pragma warning restore CA2100

    /// <summary>Writes a transcript whole: its file row and every message.</summary>
    private static void Write(SqliteConnection connection, SqliteTransaction transaction, string file, FileState state)
    {
        using var upsert = connection.CreateCommand();
        upsert.Transaction = transaction;
        upsert.CommandText = "INSERT INTO files (path, offset, model, previous) VALUES ($path, $offset, $model, $previous)";
        _ = upsert.Bind("$path", file).Bind("$offset", state.Offset).Bind("$model", state.Model).Bind("$previous", state.Previous);
        _ = upsert.ExecuteNonQuery();
        InsertMessages(connection, transaction, file, state.Messages);
    }

    /// <summary>Writes what a saved transcript gained: its new offset, and only the messages added or changed since.</summary>
    private static void Append(SqliteConnection connection, SqliteTransaction transaction, string file, FileState state)
    {
        using var move = connection.CreateCommand();
        move.Transaction = transaction;
        move.CommandText = "UPDATE files SET offset = $offset, model = $model, previous = $previous WHERE path = $path";
        _ = move.Bind("$path", file).Bind("$offset", state.Offset).Bind("$model", state.Model).Bind("$previous", state.Previous);
        _ = move.ExecuteNonQuery();
        InsertMessages(connection, transaction, file, state.ChangedIds.Where(state.Messages.ContainsKey).Select(id => KeyValuePair.Create(id, state.Messages[id])));
    }

    private static void InsertMessages(SqliteConnection connection, SqliteTransaction transaction, string file, IEnumerable<KeyValuePair<string, (DateTimeOffset? At, ModelTokens Tokens)>> messages)
    {
        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = "INSERT OR REPLACE INTO messages (path, id, at, model, input, cache_read, cache_write, output) VALUES ($path, $id, $at, $model, $input, $read, $write, $output)";
        foreach (var (id, (at, tokens)) in messages)
        {
            insert.Parameters.Clear();
            _ = insert.Bind("$path", file).Bind("$id", id).Bind("$at", at?.ToString("O", CultureInfo.InvariantCulture)).Bind("$model", tokens.Model)
                .Bind("$input", tokens.Input).Bind("$read", tokens.CacheRead).Bind("$write", tokens.CacheWrite).Bind("$output", tokens.Output);
            _ = insert.ExecuteNonQuery();
        }
    }
}
