using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>What a card can be linked to (issue 5247).</summary>
[JsonConverter(typeof(StrictEnumConverter<BoardCardLinkKind>))]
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

    /// <summary>A Linear issue the card also stands for, by its uuid (issue 5983). Sindri writes it when a sync uses a card made by hand; a caller can't.</summary>
    [JsonStringEnumMemberName("source")]
    Source,
}
