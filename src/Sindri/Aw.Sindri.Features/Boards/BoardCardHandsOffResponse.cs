using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>The answer of a hands-off write.</summary>
/// <param name="Accepted">The command id and the sequence of the flag's event (the read-your-writes token); 0 when the card had the flag already.</param>
/// <param name="Card">The card as the views will hold it.</param>
/// <param name="Changed">Whether the flag changed; false when the card had it already (hands-off on still cancels the runs again).</param>
/// <param name="Cancelled">For hands-off on: the card's runs this call cancelled. Empty for off.</param>
/// <param name="StillRunning">For hands-off on: the runs whose cancel failed. The card is hands-off all the same; repeat the command, or cancel the run by hand.</param>
/// <param name="Unread">For hands-off on: why the card's runs could not be listed ('code: message'), or null. The card is hands-off all the same; repeat the command.</param>
internal sealed record BoardCardHandsOffResponse(
    CommandAccepted Accepted, BoardCardRow Card, bool Changed, IReadOnlyList<WorkflowRunId> Cancelled, IReadOnlyList<BoardCardRunLeft> StillRunning, string? Unread = null);
