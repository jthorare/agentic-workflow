using System.Text.Json.Serialization;

namespace Aw.CodeIndex.Features.FindDuplicates;

/// <summary>Whether the duplicate check could read an index.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DuplicatesState>))]
public enum DuplicatesState
{
    /// <summary>The repo's index answered; the findings are complete.</summary>
    [JsonStringEnumMemberName("ok")]
    Ok,

    /// <summary>The repo is not in Sindri's profile or has no index yet: nothing was checked, and a caller falls back to its own search.</summary>
    [JsonStringEnumMemberName("not-indexed")]
    NotIndexed,
}
