using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>One event the Mate watch wakes on (issue 5730): identifiers and codes only, never provider or owner text.</summary>
/// <param name="Sequence">Its ledger sequence; the details are read from there.</param>
/// <param name="Kind">What happened.</param>
/// <param name="Card">The card it concerns, when one does.</param>
/// <param name="Subject">The run, launch, decision or pull request ('owner/name#42').</param>
/// <param name="Code">The outcome or reason code; 'other' for a word not known here.</param>
public sealed record MateEvent(long Sequence, MateEventKind Kind, BoardCardId? Card = null, string? Subject = null, string? Code = null)
{
    /// <inheritdoc />
    public override string ToString() => "MateEvent(hidden)";
}
