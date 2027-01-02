using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Outcome of placing a Linear triage issue onto the dedicated Triage board.</summary>
/// <param name="Board">The Triage board's id.</param>
/// <param name="BoardName">The Triage board's display name.</param>
/// <param name="Card">The upserted card's id.</param>
/// <param name="Column">The column the card sits in (typically 'To Do').</param>
/// <param name="DispatchedRun">The first workflow run started by column-bound 'enter' bindings, or null when none fired.</param>
public sealed record TriageBoardCardAdded(BoardId Board, string BoardName, BoardCardId Card, string Column, WorkflowRunId? DispatchedRun = null);
