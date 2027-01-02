using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Core.Boards;

/// <summary>What the fold knows about one card of the board.</summary>
internal sealed class BoardNumbersCard
{
    public string Title { get; set; } = string.Empty;

    public string Column { get; set; } = string.Empty;

    public string? PrimaryPr { get; set; }

    public BoardCardProofSummary? Proof { get; set; }

    public CardProofPolicy? ProofPolicy { get; set; }

    public bool HandsOff { get; set; }

    /// <summary>Whether it entered the finished column in the period.</summary>
    public bool EnteredDone { get; set; }

    public bool Active { get; set; }

    public HashSet<string> Prs { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<BoardRescue> Rescues { get; } = [];

    /// <summary>The workflows that already ran for it.</summary>
    public HashSet<string> Workflows { get; } = new(StringComparer.Ordinal);
}
