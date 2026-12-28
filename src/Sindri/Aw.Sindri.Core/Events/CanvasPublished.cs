using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A page was published or replaced with a new version on a board or card (W39, #6098).</summary>
public sealed record CanvasPublished(CanvasId Canvas, BoardId Board, BoardCardId? Card, int Version, string ContentHash);
