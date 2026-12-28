namespace Aw.Sindri.Core.Boards;

/// <summary>What a card's status is made from, after its run and its agents are joined to it.</summary>
/// <param name="HandsOff">Whether the owner took the card out of automation.</param>
/// <param name="Asking">Whether an open decision or an asking agent waits on a person. A question of the run itself is read from <paramref name="Run"/>.</param>
/// <param name="AtWork">Whether an agent of the card works now.</param>
/// <param name="Run">The card's latest workflow run, or null.</param>
/// <param name="Finished">Whether the card is in a finished column.</param>
/// <param name="Shipped">Whether it shipped.</param>
/// <param name="Merged">Whether its pull request merged.</param>
/// <param name="AskingSince">When the asking agent or the open decision began to wait; null when unknown. A run's own question counts from its step.</param>
/// <param name="WorkingSince">When an agent of the card began to work; null when none does or it is unknown.</param>
public sealed record CardFacts(bool HandsOff, bool Asking, bool AtWork, BoardCardRunSummary? Run, bool Finished, bool Shipped, bool Merged, DateTimeOffset? AskingSince = null, DateTimeOffset? WorkingSince = null)
{
    /// <summary>Since when an agent of the card ended its turn with background work of its own still running; null when none did, or no hook said so.</summary>
    public DateTimeOffset? BackgroundSince { get; init; }

    /// <summary>When a person stopped the card's last agent; null when it ended in another way or runs.</summary>
    public DateTimeOffset? StoppedAt { get; init; }
}
