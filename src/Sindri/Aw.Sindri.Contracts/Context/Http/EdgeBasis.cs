using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>Where an edge came from (spec §3).</summary>
[JsonConverter(typeof(StrictEnumConverter<EdgeBasis>))]
public enum EdgeBasis
{
    /// <summary>The parser's call sites, resolved by name.</summary>
    [JsonStringEnumMemberName("syntax")]
    Syntax,

    /// <summary>graphify's graph, merged in.</summary>
    [JsonStringEnumMemberName("graphify")]
    Graphify,
}
