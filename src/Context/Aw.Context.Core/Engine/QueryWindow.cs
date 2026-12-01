using System.Globalization;
using System.Text.Json.Serialization;

namespace Aw.Context.Core.Engine;

/// <summary>
/// The page of ranked records a caller reads (#3370): the query fetches only the records at ranks <see cref="Offset"/> + 1 to
/// <see cref="Offset"/> + <see cref="Limit"/>, and the answer counts every match. No window = the first <see cref="DefaultRecordLimit"/> records and
/// <see cref="DefaultCodeLimit"/> code files (#3673). The code files are ranked apart from the records, so a later page (<see cref="FromCursor"/>)
/// carries where each list stopped: <see cref="CodeOffset"/> and <see cref="CodeLimit"/> (both default to <see cref="Offset"/> and <see cref="Limit"/>).
/// </summary>
/// <param name="Offset">How many ranked records to skip (0 or more).</param>
/// <param name="Limit">How many ranked records to read (1 or more).</param>
public sealed record QueryWindow([property: JsonPropertyName("offset")] int Offset, [property: JsonPropertyName("limit")] int Limit)
{
    /// <summary>The records read when the caller sets no limit.</summary>
    public const int DefaultRecordLimit = 10;

    /// <summary>The code files returned when the caller sets no limit.</summary>
    public const int DefaultCodeLimit = 25;

    /// <summary>How many ranked code files to skip; null = <see cref="Offset"/>.</summary>
    [JsonPropertyName("codeOffset")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? CodeOffset { get; init; }

    /// <summary>How many ranked code files to return; null = <see cref="Limit"/>.</summary>
    [JsonPropertyName("codeLimit")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? CodeLimit { get; init; }

    /// <summary>The cursor of the page after one that stopped at these positions: "records:code", each the rank position the next page starts at.</summary>
    /// <param name="records">How many ranked records the pages so far passed.</param>
    /// <param name="code">How many ranked code files the pages so far passed.</param>
    /// <returns>The cursor text.</returns>
    public static string Cursor(int records, int code) =>
        string.Create(CultureInfo.InvariantCulture, $"{records}:{code}");

    /// <summary>The window of the page a cursor names: both lists continue where the last page stopped and share the limit (the defaults when none).</summary>
    /// <param name="cursor">A previous answer's nextCursor, "records:code" or one whole number for both lists.</param>
    /// <param name="limit">The caller's limit for records and code files alike, or null.</param>
    /// <returns>The window, or null when the cursor is not one.</returns>
    public static QueryWindow? FromCursor(string cursor, int? limit)
    {
        var parts = cursor.Split(':');
        if (parts.Length > 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var records)
            || !int.TryParse(parts[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var code))
        {
            return null;
        }

        return new QueryWindow(records, limit ?? DefaultRecordLimit) { CodeOffset = code, CodeLimit = limit ?? DefaultCodeLimit };
    }
}
