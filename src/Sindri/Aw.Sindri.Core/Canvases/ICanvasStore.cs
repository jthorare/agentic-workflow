using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Canvases;

/// <summary>Stores pages and their cleaned content blobs by hash (W39, #6098).</summary>
public interface ICanvasStore
{
    /// <summary>Stores a new page or replaces an active page in place with the next version; refuses a removed page with <c lang="text">SND-CANVAS-404</c>.</summary>
    public ValueTask<Result<CanvasPage>> Save(CanvasPage page, CancellationToken cancellationToken);
    /// <summary>Reads one page by id, including a removed tombstone (with no blocks), or null if unknown.</summary>
    public ValueTask<Result<CanvasPage?>> Get(CanvasId id, CancellationToken cancellationToken);
    /// <summary>Lists active pages of <paramref name="board"/> (and <paramref name="card"/> when set), marked first then newest.</summary>
    public ValueTask<Result<IReadOnlyList<CanvasPage>>> List(BoardId board, BoardCardId? card, CancellationToken cancellationToken);
    /// <summary>Sets or clears the favourite mark on an active page.</summary>
    public ValueTask<Result<CanvasPage>> Mark(CanvasId id, bool marked, CancellationToken cancellationToken);
    /// <summary>Marks a page removed and clears its blocks while keeping its tombstone.</summary>
    public ValueTask<Result<CanvasPage>> Remove(CanvasId id, CancellationToken cancellationToken);
}
