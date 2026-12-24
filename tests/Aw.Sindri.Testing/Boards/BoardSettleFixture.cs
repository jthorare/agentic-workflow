using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Testing.Boards;

/// <summary>A port over one seeded <see cref="BoardSettleCase"/>.</summary>
/// <param name="Port">The port.</param>
/// <param name="Run">The run that asks.</param>
/// <param name="Card">The seeded card.</param>
/// <param name="LastColumn">The last column of the card's board.</param>
public sealed record BoardSettleFixture(IBoardSettlePort Port, WorkflowRunId Run, BoardCardId Card, string LastColumn);
