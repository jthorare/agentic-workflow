using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Where a reply from this card would go now.</summary>
/// <param name="Availability">'ready', 'unavailable', 'busy' (a send is running) or 'uncertain' (a send whose delivery is unknown).</param>
/// <param name="Route">'question' or 'terminal' when ready.</param>
/// <param name="Target">The token a send must name.</param>
/// <param name="Reason">Why nothing can be sent.</param>
/// <param name="PendingReplyId">The outstanding send.</param>
/// <param name="Question">The question the run asks, when the route is 'question'.</param>
public sealed record CardReplyState(string Availability, string? Route = null, string? Target = null, string? Reason = null, BoardReplyId? PendingReplyId = null, string? Question = null)
{
    public IReadOnlyList<string> Choices { get; init; } = [];
    public bool FreeText { get; init; }
    public string? Observed { get; init; }
    public string? Recommended { get; init; }
    public string? LastMessage { get; init; }
    public string? Agent { get; init; }
    public string? Run { get; init; }
    public string? Node { get; init; }
    public bool InTerminal { get; init; }
    public bool CanWait { get; init; }
    public IReadOnlyList<CardReplyWaiting>? Waiting { get; init; }
}
