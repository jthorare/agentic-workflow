using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>Priority rank by which <see cref="SemanticTargetMatcher"/> resolved a DOM element (never blind coordinates).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SemanticMatchRank>))]
public enum SemanticMatchRank
{
    /// <summary>No visible semantic target matched.</summary>
    [JsonStringEnumMemberName("none")]
    None = 0,

    /// <summary>Highest priority: exact data-testid match.</summary>
    [JsonStringEnumMemberName("testId")]
    TestId = 1,

    /// <summary>Second priority: ARIA role and accessible name match.</summary>
    [JsonStringEnumMemberName("ariaRoleAndName")]
    AriaRoleAndName = 2,

    /// <summary>Third priority: application key match.</summary>
    [JsonStringEnumMemberName("appKey")]
    AppKey = 3,

    /// <summary>Fourth priority: explicit CSS selector match.</summary>
    [JsonStringEnumMemberName("cssSelector")]
    CssSelector = 4,
}
