using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A page was removed from its board or card (W39, #6098).</summary>
public sealed record CanvasRemoved(CanvasId Canvas, BoardId Board, BoardCardId? Card);
