using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What a 'board_card_link' node asks <see cref="IBoardWritePort"/> to link onto a card.</summary>
/// <param name="Card">The card id.</param>
/// <param name="Kind">What to link (pr, evidence, run, session, branch).</param>
/// <param name="Reference">The link reference ('owner/repo#42' for a PR, path/URL for evidence, id for run/session, 'owner/repo:branch').</param>
/// <param name="Primary">Make the PR the card's primary PR (only applies when <paramref name="Kind"/> is <see cref="BoardCardLinkKind.Pr"/>).</param>
/// <param name="From">Optional provenance label for the link.</param>
public sealed record BoardCardToLink(BoardCardId Card, BoardCardLinkKind Kind, string Reference, bool Primary = false, string? From = null)
{
    /// <summary>The run that links; null for a caller that is no workflow step.</summary>
    public WorkflowRunId? Run { get; init; }
}
