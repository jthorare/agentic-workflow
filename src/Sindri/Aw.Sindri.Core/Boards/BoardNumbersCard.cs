namespace Aw.Sindri.Core.Boards;

/// <summary>What the fold knows about one card of the board.</summary>
internal sealed class BoardNumbersCard
{
    public string Title { get; set; } = string.Empty;

    public string Column { get; set; } = string.Empty;

    public bool HandsOff { get; set; }

    /// <summary>Whether it entered the finished column in the period.</summary>
    public bool EnteredDone { get; set; }

    /// <summary>Whether the post-merge settle moved it there, which it does only for a merged pull request.</summary>
    public bool Settled { get; set; }

    public bool Active { get; set; }

    public HashSet<string> Prs { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<BoardRescue> Rescues { get; } = [];

    /// <summary>The workflows that already ran for it.</summary>
    public HashSet<string> Workflows { get; } = new(StringComparer.Ordinal);
}
