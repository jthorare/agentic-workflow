using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What one cancel pass over a hands-off card's runs did.</summary>
/// <param name="Cancelled">The runs whose cancel was delivered, or that had ended already.</param>
/// <param name="StillRunning">The runs whose cancel failed; the next pass tries them again.</param>
/// <param name="Unread">Why the card's runs could not be listed ('code: message'), or null when they were. Nothing was cancelled then.</param>
internal sealed record BoardCardRunsStopped(IReadOnlyList<WorkflowRunId> Cancelled, IReadOnlyList<BoardCardRunLeft> StillRunning, string? Unread = null)
{
    /// <summary>Gets a value indicating whether every run of the card is cancelled.</summary>
    public bool Clean => StillRunning.Count == 0 && Unread is null;
}
