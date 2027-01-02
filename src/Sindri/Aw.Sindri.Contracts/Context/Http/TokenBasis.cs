using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>Where the token counts of a ‘ModelAnswer’ came from (the ledger's 'tokenBasis').</summary>
[JsonConverter(typeof(StrictEnumConverter<TokenBasis>))]
public enum TokenBasis
{
    /// <summary>The port counted characters / 4 (the default: no CLI reports usage yet).</summary>
    [JsonStringEnumMemberName("estimated")]
    Estimated,

    /// <summary>The CLI said.</summary>
    [JsonStringEnumMemberName("reported")]
    Reported,
}
