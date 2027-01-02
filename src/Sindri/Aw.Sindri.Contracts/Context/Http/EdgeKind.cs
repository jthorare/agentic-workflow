using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>A directed relation between two symbols (spec §3).</summary>
[JsonConverter(typeof(StrictEnumConverter<EdgeKind>))]
public enum EdgeKind
{
    /// <summary>The source calls the target.</summary>
    [JsonStringEnumMemberName("calls")]
    Calls,

    /// <summary>The source inherits or implements the target.</summary>
    [JsonStringEnumMemberName("inherits")]
    Inherits,
}
