using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Where a reply from this card would go now.</summary>
/// <param name="Availability">'ready', 'unavailable', 'busy' (a send is running) or 'uncertain' (a send whose delivery is unknown).</param>
/// <param name="Route">'question' or 'terminal' when ready.</param>
/// <param name="Target">The token a send must name.</param>
/// <param name="Reason">Why nothing can be sent.</param>
/// <param name="PendingReplyId">The outstanding send.</param>
/// <param name="Question">The question the run asks, when the route is 'question'.</param>
public sealed record CardReplyState(
    string Availability,
    string? Route = null,
    string? Target = null,
    string? Reason = null,
    BoardReplyId? PendingReplyId = null,
    string? Question = null)
{
    /// <summary>The answers the question takes; empty when it takes any text.</summary>
    public IReadOnlyList<string> Choices { get; init; } = [];
    /// <summary>True when a question with choices also takes a typed answer.</summary>
    public bool FreeText { get; init; }
    /// <summary>What was seen that led to the question, or null.</summary>
    public string? Observed { get; init; }
    /// <summary>The choice the asker recommends, or null.</summary>
    public string? Recommended { get; init; }
    /// <summary>The whole last message of the agent the reply goes to, or null. Untrusted text.</summary>
    public string? LastMessage { get; init; }
    /// <summary>The agent the next reply goes to, as the card's session link names it, and its run when it is a step's; null when no terminal takes the reply (issue 6393).</summary>
    public string? Agent { get; init; }
    /// <summary>The run that asks, when the route is 'question'.</summary>
    public string? Run { get; init; }
    /// <summary>The step of that run that asks.</summary>
    public string? Node { get; init; }
    /// <summary>True for a question an agent session asked, so its terminal answers it.</summary>
    public bool InTerminal { get; init; }
    /// <summary>True when nothing runs and a reply can still be sent to wait for the card's agent, with ‘Target’.</summary>
    public bool CanWait { get; init; }
    /// <summary>The messages that wait for the card's agent, oldest first; absent when none does.</summary>
    public IReadOnlyList<CardReplyWaiting>? Waiting { get; init; }
}
