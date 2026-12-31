using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Json;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>What a file-map entry is.</summary>
[JsonConverter(typeof(StrictEnumConverter<FileEntryType>))]
public enum FileEntryType
{
    /// <summary>A directory.</summary>
    [JsonStringEnumMemberName("dir")]
    Dir,

    /// <summary>A file.</summary>
    [JsonStringEnumMemberName("file")]
    File,
}
