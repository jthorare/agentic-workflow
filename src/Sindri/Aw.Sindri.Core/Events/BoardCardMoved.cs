using System.Text.Json.Serialization;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A card moved to another column.</summary>
/// <param name="Card">The card.</param>
/// <param name="Column">The new column.</param>
/// <param name="Version">The card's version after the move.</param>
public sealed record BoardCardMoved(BoardCardId Card, string Column, long Version)
{
    /// <summary>Whether this move archived the card (post-merge settle); false unarchives.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Archived { get; init; }

    /// <summary>The run whose success moved the card (Auto-move, issue 5567); null for every other move.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WorkflowRunId? Run { get; init; }
}
