using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Boards;

/// <summary>How the owner asked for a merge (seam B of the work team). The default is <see cref="Press"/>.</summary>
[JsonConverter(typeof(StrictEnumConverter<MergeGesture>))]
public enum MergeGesture
{
    /// <summary>A press on Merge.</summary>
    [JsonStringEnumMemberName("press")]
    Press,

    /// <summary>A drag of the card to Done.</summary>
    [JsonStringEnumMemberName("drag")]
    Drag,
}
