using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Boards;

/// <summary>What allowed a merge (seam B of the work team).</summary>
[JsonConverter(typeof(StrictEnumConverter<MergeAllowance>))]
public enum MergeAllowance
{
    /// <summary>The owner's press on Merge.</summary>
    [JsonStringEnumMemberName("press")]
    Press,

    /// <summary>The owner's drag to Done.</summary>
    [JsonStringEnumMemberName("drag")]
    Drag,

    /// <summary>A permission given before.</summary>
    [JsonStringEnumMemberName("permission")]
    Permission,
}
