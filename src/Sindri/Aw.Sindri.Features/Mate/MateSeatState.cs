using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Features.Mate;

/// <summary>What the Mate's session is right now (issue 5955).</summary>
/// <param name="Exists">True while a Rex or tmux session of the Mate exists, also one whose agent ended.</param>
/// <param name="Alive">True while its agent runs. A tmux session whose pane is dead exists and is not alive.</param>
/// <param name="Rex">The Rex block when the Mate runs natively in Rex, else null.</param>
internal sealed record MateSeatState(bool Exists, bool Alive, MateRexBlock? Rex = null)
{
    /// <summary>No session at all.</summary>
    internal static MateSeatState None { get; } = new(Exists: false, Alive: false);

    /// <summary>
    /// An agent that runs with nothing to attach to yet: Rex has the Mate's session and has not placed its block. Also what a read that got no answer
    /// counts as, because a host that does not answer is no sign that the agent ended (issue 5966).
    /// </summary>
    internal static MateSeatState Unseen { get; } = new(Exists: false, Alive: true);
}
