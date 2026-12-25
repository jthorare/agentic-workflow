using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Aw.Kernel.Ids;
using Aw.Kernel.Json;
using Vogen;

namespace Aw.Sindri.Core.Ids;

/// <summary>A page's id (W39, #6098): cnv_ and 26 lowercase Crockford base32 digits.</summary>
[ValueObject<string>(comparison: ComparisonGeneration.Omit)]
[JsonConverter(typeof(StringIdJsonConverter<CanvasId>))]
public readonly partial struct CanvasId : ITypedId<CanvasId, string>
{
    private const string Prefix = "cnv_";

    /// <summary>A new id from the id port.</summary>
    /// <param name="ids">The id port.</param>
    /// <returns>The id.</returns>
    public static CanvasId New(IIdGenerator ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return From(Prefix + CrockfordBase32.Encode(ids.NewId(), uppercase: false));
    }

    private static Validation Validate(string value) =>
        Shape.IsMatch(value) ? Validation.Ok : Validation.Invalid("A page id is 'cnv_' and 26 lowercase Crockford base32 digits");

    [GeneratedRegex("^cnv_[0-7][0-9a-hjkmnp-tv-z]{25}\\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Shape { get; }
}
