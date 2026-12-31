using Aw.Sindri.Contracts.Boards.Http;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>What a fenced read carries to the one decision writer: its token, the target before the first page and its card.</summary>
/// <param name="Fence">The read's token, already collecting.</param>
/// <param name="Before">The target before the first page.</param>
/// <param name="Card">The board card the read is bound to, or null for a read with no card.</param>
public sealed record RecheckGuard(RecheckFence Fence, TargetSnapshot Before, RecheckCardBinding? Card);
