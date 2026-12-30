using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>Whether an observed request passed through the local workshop chaos proxy.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ResourceCoverage>))]
public enum ResourceCoverage
{
    /// <summary>Traffic bypassed the proxy or hit a foreign origin outside proxy coverage.</summary>
    [JsonStringEnumMemberName("uncovered")]
    Uncovered = 0,

    /// <summary>Traffic flowed through the local proxy on an owned or preview origin.</summary>
    [JsonStringEnumMemberName("covered")]
    Covered = 1,
}
