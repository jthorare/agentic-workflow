using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Ids;

/// <summary>
/// A todo's id (todo spec §4.1): 'td_' and a 26-character ULID in Crockford base32, lowercase (the note writes it as the block id '^td-…'). The ULID is the
/// id port's GUID (v7 in production, so ids sort by creation) written as 128 bits in 26 five-bit digits.
/// </summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<TodoId>))]
public readonly partial struct TodoId : ITypedId<TodoId, string>
{
    private const string Prefix = "td_";

    /// <summary>A new id from the id port.</summary>
    /// <param name="ids">The id port (a GUIDv7 in production, a sequence in tests).</param>
    /// <returns>The id.</returns>
    public static TodoId New(IIdGenerator ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return From(Prefix + CrockfordBase32.Encode(ids.NewId(), uppercase: false));
    }

    private static Validation Validate(string value) =>
        Shape.IsMatch(value) ? Validation.Ok : Validation.Invalid("A todo id is 'td_' and 26 lowercase Crockford base32 digits");

    [GeneratedRegex("^td_[0-7][0-9a-hjkmnp-tv-z]{25}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Shape { get; }
}
