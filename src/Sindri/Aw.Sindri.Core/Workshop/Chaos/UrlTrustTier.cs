using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>URL trust tier (D5): defaults to <see cref="Foreign"/> unless explicitly promoted.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UrlTrustTier>))]
public enum UrlTrustTier
{
    /// <summary>External or unclassified origin; write/mutation chaos rules are refused.</summary>
    [JsonStringEnumMemberName("foreign")]
    Foreign = 0,

    /// <summary>Shared preview deployment; write/mutation chaos rules are refused.</summary>
    [JsonStringEnumMemberName("preview")]
    Preview = 1,

    /// <summary>Locally owned workshop application; all chaos actions are permitted.</summary>
    [JsonStringEnumMemberName("owned")]
    Owned = 2,
}
