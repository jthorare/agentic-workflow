using Aw.Judge.Core.Decisions;
using Aw.Judge.Core.Ids;
using Aw.Judge.Core.Providers;
using Aw.Kernel.Data;
using Microsoft.Data.Sqlite;

namespace Aw.Judge.Infrastructure.Sqlite;

/// <summary>
/// Maps DecisionSql.Find's columns: the decision (0-14), its detail row (15-22, null when absent), then the decision's usage
/// and hook call (23-26, added by 0007; NULL is unknown).
/// </summary>
/// <param name="json">Reads the JSON text columns.</param>
internal sealed class DecisionMapper(DecisionJson json) : IRowMapper<DecisionRecord>
{
    public DecisionRecord Map(SqliteDataReader reader) => new()
    {
        Id = DecisionId.From(reader.GetString(0)),
        Ts = SqliteRead.GetTimestamp(reader, 1),
        Question = reader.GetString(2),
        ContentClass = reader.GetString(3),
        Provider = reader.GetString(4),
        Decision = reader.IsDBNull(5) ? null : reader.GetString(5),
        Confidence = Double(reader, 6),
        ReasonCode = reader.GetString(7),
        LatencyMs = Long(reader, 8),
        InputDigest = reader.GetString(9),
        UndoneAt = reader.IsDBNull(10) ? null : SqliteRead.GetTimestamp(reader, 10),
        ChainPosition = Int(reader, 11),
        Skipped = json.Skipped(reader.GetString(12)),
        Outcome = DecisionText.Outcome(reader.GetString(13)),
        ApprovedAt = reader.IsDBNull(14) ? null : SqliteRead.GetTimestamp(reader, 14),
        Usage = Usage(reader),
        HookCall = reader.IsDBNull(26) || !HookCall.TryFrom(reader.GetString(26), out var call) ? null : call,
        Details = reader.IsDBNull(15) ? null : Details(reader),
    };

    // Both counts, or no usage: a row with only one count is read as unknown rather than half a usage.
    private static ProviderUsage? Usage(SqliteDataReader reader) =>
        reader.IsDBNull(23) || reader.IsDBNull(24)
            ? null
            : new ProviderUsage(Long(reader, 23), Long(reader, 24)) { Model = reader.IsDBNull(25) ? null : reader.GetString(25) };

    // A column that holds text (or a blob) where the judge writes a number is the row's problem: say which column.
    private static double Double(SqliteDataReader reader, int ordinal) => Read(reader, ordinal, static (r, i) => r.GetDouble(i));

    private static long Long(SqliteDataReader reader, int ordinal) => Read(reader, ordinal, static (r, i) => r.GetInt64(i));

    private static int Int(SqliteDataReader reader, int ordinal) => Read(reader, ordinal, static (r, i) => r.GetInt32(i));

    private static T Read<T>(SqliteDataReader reader, int ordinal, Func<SqliteDataReader, int, T> get)
    {
        // SQLite coerces text to a number (0 for 'high') instead of failing, so look at what is stored first.
        if (reader.GetFieldType(ordinal) != typeof(long) && reader.GetFieldType(ordinal) != typeof(double))
        {
            throw new InvalidDataException($"Column {reader.GetName(ordinal)} holds {reader.GetValue(ordinal).GetType().Name} '{reader.GetValue(ordinal)}', not a number.");
        }

        try
        {
            return get(reader, ordinal);
        }
        catch (Exception exception) when (exception is FormatException or InvalidCastException or OverflowException or InvalidOperationException)
        {
            throw new InvalidDataException($"Column {reader.GetName(ordinal)} holds {reader.GetValue(ordinal).GetType().Name} '{reader.GetValue(ordinal)}', not a {typeof(T).Name} number.", exception);
        }
    }

    private DecisionDetails Details(SqliteDataReader reader) => new()
    {
        InputJson = reader.GetString(16),
        Probabilities = json.Probabilities(reader.IsDBNull(17) ? null : reader.GetString(17)),
        RulesOpinion = reader.IsDBNull(18) ? null : reader.GetString(18),
        Agreement = reader.IsDBNull(19) ? null : DecisionText.AgreementOf(reader.GetString(19)),
        SessionId = reader.IsDBNull(20) ? null : SessionId.From(reader.GetString(20)),
        Reasons = json.Reasons(reader.IsDBNull(21) ? null : reader.GetString(21)),
        SentImages = json.SentImages(reader.IsDBNull(22) ? null : reader.GetString(22)),
    };
}
