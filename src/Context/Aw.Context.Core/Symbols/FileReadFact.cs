using System.Text.Json.Serialization;

namespace Aw.Context.Core.Symbols;

/// <summary>What the code index read of one file of the file map.</summary>
[JsonConverter(typeof(StrictEnumConverter<FileReadFact>))]
public enum FileReadFact
{
    /// <summary>The answer does not say the index read the file.</summary>
    [JsonStringEnumMemberName("not-indexed")]
    NotIndexed,

    /// <summary>The index read and parsed the file; it may define no symbols.</summary>
    [JsonStringEnumMemberName("read")]
    Read,

    /// <summary>The index holds the file but the parser skipped it.</summary>
    [JsonStringEnumMemberName("skipped")]
    ParseSkipped,
}
