using System.Text.Json;
using Aw.Kernel;
using Aw.Transcripts.Core;
using Aw.Transcripts.Infrastructure.Files;
using Microsoft.Data.Sqlite;

namespace Aw.Transcripts.Infrastructure.Reading;

/// <summary>Read spoken steps and tool names from a local Antigravity conversation.</summary>
internal static class AntigravityReader
{
    internal static Result<ParsedFile> Read(TranscriptFile file, Func<string, string> scrub, bool withTurns, CancellationToken cancellationToken)
    {
        var parsed = new ParsedFile();
        try
        {
            Summary(file.Path, parsed);
            using var db = Open(file.Path);
            using var command = db.CreateCommand();
            command.CommandText = "SELECT idx, CASE WHEN length(step_payload)<=1048576 AND step_format=0 THEN step_payload END FROM steps WHERE step_type=14 OR ($full AND step_type IN (15,132)) ORDER BY idx";
            _ = command.Parameters.AddWithValue("$full", withTurns);
            using var rows = command.ExecuteReader();
            while (rows.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (rows[1] is byte[] payload && rows.GetInt64(0) is >= 0 and < int.MaxValue)
                {
                    AntigravityWire.Append(parsed, rows.GetInt32(0) + 1, payload, file.ModifiedAt, scrub);
                }
                else
                {
                    parsed.SkippedLines++;
                }
            }

            return parsed;
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException or InvalidCastException or FormatException)
        {
            return TranscriptsErrors.Unreadable.With($"{file.SessionOf().Value}: {ex.GetType().Name}");
        }
    }

    internal static SqliteConnection Open(string path)
    {
        // Without a WAL, a closed database can be read without creating shared-memory files.
        var source = File.Exists(path + "-wal") ? path : new Uri(path).AbsoluteUri + "?immutable=1";
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = source,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
            DefaultTimeout = 1,
        }.ToString());
        try
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "PRAGMA trusted_schema=OFF; PRAGMA query_only=ON; PRAGMA cache_size=-1024;";
            _ = command.ExecuteNonQuery();
            return db;
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }

    internal static string SummaryPath(string path) => Path.GetFullPath(Path.Combine(path, "..", "..", "conversation_summaries.db"));

    internal static void Summary(string path, ParsedFile file)
    {
        var summary = SummaryPath(path);
        if (!File.Exists(summary))
        {
            return;
        }

        try
        {
            using var db = Open(summary);
            using var command = db.CreateCommand();
            command.CommandText = "SELECT workspace_uris, parent_conversation_id FROM conversation_summaries WHERE conversation_id=$id LIMIT 1";
            _ = command.Parameters.AddWithValue("$id", Path.GetFileNameWithoutExtension(path));
            using var row = command.ExecuteReader();
            if (row.Read())
            {
                file.ParentThread = row.GetString(1);
                file.IsSubagent = !string.IsNullOrEmpty(file.ParentThread);
                using var json = JsonDocument.Parse(row.GetString(0));
                if (json.RootElement is { ValueKind: JsonValueKind.Array } list && list.GetArrayLength() > 0 &&
                    list[0].ValueKind == JsonValueKind.String && Uri.TryCreate(list[0].GetString(), UriKind.Absolute, out var uri) && uri.IsFile)
                {
                    file.Cwd = uri.LocalPath;
                }
            }
        }
        catch (Exception ex) when (ex is SqliteException or JsonException or InvalidCastException)
        {
            // A missing or older summary index must not hide a readable conversation.
        }
    }
}
