using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>Where a map file came from.</summary>
[JsonConverter(typeof(StrictEnumConverter<MapDocumentKind>))]
public enum MapDocumentKind
{
    /// <summary>Written by hand (YAML or JSON); provenance defaults to human.</summary>
    [JsonStringEnumMemberName("authored")]
    Authored,

    /// <summary>Written by 'context map export'.</summary>
    [JsonStringEnumMemberName("export")]
    Export,
}
