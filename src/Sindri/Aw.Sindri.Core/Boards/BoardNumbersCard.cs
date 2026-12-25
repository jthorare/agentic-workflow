namespace Aw.Sindri.Core.Boards;

/// <summary>What the fold knows about one card of the board.</summary>
internal sealed class BoardNumbersCard
{
    public string Title { get; set; } = string.Empty;

    public string Column { get; set; } = string.Empty;

    public bool HandsOff { get; set; }

    /// <summary>Its moves in the period, under the column names the board has now.</summary>
    public List<BoardNumbersMove> Moves { get; } = [];

    public bool Active { get; set; }

    public HashSet<string> Prs { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<BoardRescue> Rescues { get; } = [];

    /// <summary>The workflows that already ran for it.</summary>
    public HashSet<string> Workflows { get; } = new(StringComparer.Ordinal);
}
