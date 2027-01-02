using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>Which lens a scope node lacks.</summary>
[JsonConverter(typeof(StrictEnumConverter<GapKind>))]
public enum GapKind
{
    /// <summary>No record mentions it and no decision decides it.</summary>
    [JsonStringEnumMemberName("intent")]
    Intent,

    /// <summary>No file confirmed-implements it.</summary>
    [JsonStringEnumMemberName("code")]
    Code,
}
