using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Boards;

/// <summary>What a card can be linked to (issue 5247).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BoardCardLinkKind>))]
public enum BoardCardLinkKind
{
    /// <summary>A pull request, 'owner/name#42'.</summary>
    [JsonStringEnumMemberName("pr")]
    Pr,

    /// <summary>A workflow run, by its id.</summary>
    [JsonStringEnumMemberName("run")]
    Run,

    /// <summary>An agent session, by its id.</summary>
    [JsonStringEnumMemberName("session")]
    Session,

    /// <summary>A branch, 'owner/name:branch'.</summary>
    [JsonStringEnumMemberName("branch")]
    Branch,

    /// <summary>A piece of evidence: a link or a path.</summary>
    [JsonStringEnumMemberName("evidence")]
    Evidence,
}
