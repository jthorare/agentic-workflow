using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Mate;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Mate;

/// <summary>
/// The scratch store on SQLite: a 4 MiB page cache, no memory mapping and a page cap, so neither memory nor disk grows with the ledger past the bound. It is
/// thrown away with the scan, so it keeps no journal.
/// </summary>
internal sealed class SqliteMateScanIndex : IMateScanIndex
{
    private const int PageBytes = 4096;

    private const string Schema = """
        CREATE TABLE lookup (slot INTEGER NOT NULL, k TEXT NOT NULL, v TEXT NOT NULL, UNIQUE (slot, k));
        CREATE INDEX lookup_value ON lookup (slot, v);
        CREATE TABLE found (seq INTEGER PRIMARY KEY, kind INTEGER NOT NULL, card TEXT, subject TEXT, code TEXT, closed_by TEXT, closed_with TEXT);
        CREATE INDEX found_by ON found (closed_by) WHERE closed_by IS NOT NULL;
        CREATE INDEX found_with ON found (closed_with) WHERE closed_with IS NOT NULL;
        """;

    private const string SetSql = "INSERT INTO lookup (slot, k, v) VALUES ($slot, $k, $v) ON CONFLICT (slot, k) DO UPDATE SET v = excluded.v";
    private const string GetSql = "SELECT v FROM lookup WHERE slot = $slot AND k = $k";
    private const string PrefixSql = "SELECT v FROM lookup WHERE slot = $slot AND k >= $k AND k < $end ORDER BY rowid LIMIT 1";
    private const string KeySql = "SELECT k FROM lookup WHERE slot = $slot AND v = $v ORDER BY rowid LIMIT 1";
    private const string RemoveSql = "DELETE FROM lookup WHERE slot = $slot AND k = $k";
    private const string RemoveValueSql = "DELETE FROM lookup WHERE slot = $slot AND v = $v";
    private const string CountSql = "SELECT COUNT(*) FROM lookup WHERE slot = $slot";
    private const string OfferSql = "INSERT OR REPLACE INTO found VALUES ($seq, $kind, $card, $subject, $code, $by, $with)";
    private const string WithdrawSql = "DELETE FROM found WHERE closed_by = $k OR closed_with = $k";
    private const string ReadSql = "SELECT seq, kind, card, subject, code FROM found WHERE seq > $seq ORDER BY seq LIMIT $max";

    private readonly string _path;
    private readonly SqliteConnection _connection;

    internal SqliteMateScanIndex(string path, long maxBytes)
    {
        _path = path;
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString());
        _connection.Open();
        var pages = Math.Max(1, maxBytes / PageBytes).ToString(CultureInfo.InvariantCulture);
        Run(string.Concat("PRAGMA page_size = 4096; PRAGMA cache_size = -4096; PRAGMA mmap_size = 0; PRAGMA journal_mode = OFF; PRAGMA synchronous = OFF; PRAGMA max_page_count = ", pages, ";"));
        Run(Schema);
    }

    public Error? Failure { get; private set; }

    public void Set(MateScanSlot slot, string key, string value) => Write(SetSql, ("$slot", (int)slot), ("$k", key), ("$v", value));

    public string? Get(MateScanSlot slot, string key) => Scalar(GetSql, ("$slot", (int)slot), ("$k", key)) as string;

    public string? FirstWithPrefix(MateScanSlot slot, string prefix) => Scalar(PrefixSql, ("$slot", (int)slot), ("$k", prefix), ("$end", prefix + '\uffff')) as string;

    public string? KeyOf(MateScanSlot slot, string value) => Scalar(KeySql, ("$slot", (int)slot), ("$v", value)) as string;

    public void Remove(MateScanSlot slot, string key) => Write(RemoveSql, ("$slot", (int)slot), ("$k", key));

    public void RemoveValue(MateScanSlot slot, string value) => Write(RemoveValueSql, ("$slot", (int)slot), ("$v", value));

    public long Count(MateScanSlot slot) => Scalar(CountSql, ("$slot", (int)slot)) is long count ? count : 0;

    public void Offer(MateEvent found, string? closedBy = null, string? closedWith = null)
    {
        ArgumentNullException.ThrowIfNull(found);
        Write(OfferSql, ("$seq", found.Sequence), ("$kind", (int)found.Kind), ("$card", found.Card?.Value), ("$subject", found.Subject), ("$code", found.Code), ("$by", closedBy), ("$with", closedWith));
    }

    public void Withdraw(string key) => Write(WithdrawSql, ("$k", key));

    public Result<IReadOnlyList<MateEvent>> Read(long after, int max)
    {
        if (Failure is { } failed)
        {
            return failed;
        }

        try
        {
            using var command = Command(ReadSql, ("$seq", after), ("$max", max));
            using var reader = command.ExecuteReader();
            var found = new List<MateEvent>();
            while (reader.Read())
            {
                var card = reader.IsDBNull(2) ? (BoardCardId?)null : BoardCardId.From(reader.GetString(2));
                found.Add(new MateEvent(reader.GetInt64(0), (MateEventKind)reader.GetInt32(1), card, Text(reader, 3), Text(reader, 4)));
            }

            return found;
        }
        catch (SqliteException e)
        {
            return Fail(e);
        }
    }

    public void Dispose()
    {
        _connection.Dispose();
        try
        {
            File.Delete(_path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Failure ??= SindriErrors.MateScanFailed.With(e.Message);   // why: the next open reclaims the file
        }
    }

    private static string? Text(SqliteDataReader reader, int column) => reader.IsDBNull(column) ? null : reader.GetString(column);

    private void Run(string sql)
    {
        using var command = Command(sql);
        _ = command.ExecuteNonQuery();
    }

    private void Write(string sql, params (string Name, object? Value)[] parameters)
    {
        if (Failure is not null)
        {
            return;
        }

        try
        {
            using var command = Command(sql, parameters);
            _ = command.ExecuteNonQuery();
        }
        catch (SqliteException e)
        {
            _ = Fail(e);
        }
    }

    private object? Scalar(string sql, params (string Name, object? Value)[] parameters)
    {
        if (Failure is not null)
        {
            return null;
        }

        try
        {
            using var command = Command(sql, parameters);
            return command.ExecuteScalar();
        }
        catch (SqliteException e)
        {
            _ = Fail(e);
            return null;
        }
    }

    private Error Fail(SqliteException e) => Failure ??= SindriErrors.MateScanFailed.With(e.Message);

    private SqliteCommand Command(string sql, params (string Name, object? Value)[] parameters)
    {
        var command = _connection.CreateCommand();
#pragma warning disable CA2100 // why: every text is a constant of this class; the one built from parts holds a number
        command.CommandText = sql;
#pragma warning restore CA2100
        foreach (var (name, value) in parameters)
        {
            _ = command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }
}
