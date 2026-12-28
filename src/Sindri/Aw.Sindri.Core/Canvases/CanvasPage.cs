using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Canvases;

/// <summary>A page an agent shows on a board or card (W39, #6098): structured data blocks only, versioned in place.</summary>
public sealed record CanvasPage(CanvasId Id, BoardId Board, string Title, int Version, string ContentHash)
{
    /// <summary>The card the page belongs to, or null for a board page.</summary>
    public BoardCardId? Card { get; init; }
    /// <summary>One scrubbed line about the page.</summary>
    public string Summary { get; init; } = string.Empty;
    /// <summary>Whether the page is marked to stand first in the board's list.</summary>
    public bool Marked { get; init; }
    /// <summary>An optional <c lang="text">https</c> link to an external page shown in the board's list.</summary>
    public string? ExternalLink { get; init; }
    /// <summary>The actor who last published this page.</summary>
    public string Author { get; init; } = string.Empty;
    /// <summary>When this version was stored (UTC).</summary>
    public DateTimeOffset UpdatedAt { get; init; }
    /// <summary>True once removed; a viewer still showing the page sees that it was removed.</summary>
    public bool Removed { get; init; }
    /// <summary>The cleaned, scrubbed data blocks of the page.</summary>
    public IReadOnlyList<CanvasBlock> Blocks { get; init; } = [];
}
