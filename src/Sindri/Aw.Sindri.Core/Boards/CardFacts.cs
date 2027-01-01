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

    /// <summary>What the card says while its agent waits for a free slot, such as 'Queued (slot 2 of 7)'; null when it waits for none.</summary>
    public string? QueuedLine { get; init; }

    /// <summary>When the card's newest start failed, with nothing started since; null when none did.</summary>
    public DateTimeOffset? StartFailedAt { get; init; }

    /// <summary>Since when its agent waits for a free slot.</summary>
    public DateTimeOffset? QueuedSince { get; init; }
}
