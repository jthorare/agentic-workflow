using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>What one line of a card's history records (issue 5247).</summary>
[JsonConverter(typeof(StrictEnumConverter<BoardCardChange>))]
public enum BoardCardChange
{
    /// <summary>The card was added.</summary>
    [JsonStringEnumMemberName("added")]
    Added,

    /// <summary>Its title or issue key changed.</summary>
    [JsonStringEnumMemberName("updated")]
    Updated,

    /// <summary>It was linked to a PR, run, session, branch or piece of evidence.</summary>
    [JsonStringEnumMemberName("linked")]
    Linked,

    /// <summary>Its primary PR changed; the line names the PR it replaced.</summary>
    [JsonStringEnumMemberName("primary")]
    Primary,

    /// <summary>A link was refused: another card holds the target.</summary>
    [JsonStringEnumMemberName("link-conflict")]
    LinkConflict,

    /// <summary>It was reopened.</summary>
    [JsonStringEnumMemberName("reopened")]
    Reopened,

    /// <summary>It moved to another column.</summary>
    [JsonStringEnumMemberName("moved")]
    Moved,

    /// <summary>Its hands-off flag changed.</summary>
    [JsonStringEnumMemberName("hands-off")]
    HandsOff,

    /// <summary>Auto-move left it where it is; the line's reason says why (issue 5567).</summary>
    [JsonStringEnumMemberName("auto-move")]
    AutoMove,

    /// <summary>The owner took it off the board.</summary>
    [JsonStringEnumMemberName("removed")]
    Removed,

    /// <summary>The owner put it back.</summary>
    [JsonStringEnumMemberName("restored")]
    Restored,

    /// <summary>Sindri recorded a proof.</summary>
    [JsonStringEnumMemberName("proof-recorded")]
    ProofRecorded,

    /// <summary>The owner said what its proof has to show.</summary>
    [JsonStringEnumMemberName("proof-policy")]
    ProofPolicySet,

    /// <summary>A person accepted a screen's new picture.</summary>
    [JsonStringEnumMemberName("proof-baseline")]
    ProofBaselineAccepted,
}
