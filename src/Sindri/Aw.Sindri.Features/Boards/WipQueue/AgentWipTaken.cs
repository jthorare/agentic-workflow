using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards.WipQueue;

/// <summary>What is taken now, with the slots whose launch does not show yet.</summary>
/// <param name="Working">The agents that work, on each board.</param>
/// <param name="Open">The sessions that are open, the idle ones too.</param>
internal sealed record AgentWipTaken(IReadOnlyDictionary<BoardId, int> Working, int Open);
