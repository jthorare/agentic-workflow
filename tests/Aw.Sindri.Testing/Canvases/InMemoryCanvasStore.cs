using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Canvases;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Testing.Canvases;

/// <summary>In-memory <see cref="ICanvasStore"/> for unit tests; satisfies <see cref="CanvasStoreContract"/>.</summary>
public sealed class InMemoryCanvasStore : ICanvasStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<CanvasId, CanvasPage> _pages = [];
    private readonly Dictionary<string, IReadOnlyList<CanvasBlock>> _blobs = new(StringComparer.Ordinal);

    public ValueTask<Result<CanvasPage>> Save(CanvasPage page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        cancellationToken.ThrowIfCancellationRequested();
        if (!CanvasRules.IsContentHash(page.ContentHash))
        {
            return ValueTask.FromResult<Result<CanvasPage>>(SindriErrors.CanvasInvalid.With("Invalid page content hash"));
        }

        lock (_gate)
        {
            var version = 1;
            var marked = page.Marked;
            if (_pages.TryGetValue(page.Id, out var existing))
            {
                if (existing.Removed)
                {
                    return ValueTask.FromResult<Result<CanvasPage>>(SindriErrors.CanvasNotFound.With($"No page {page.Id.Value}"));
                }

                if (existing.Board != page.Board || existing.Card != page.Card)
                {
                    return ValueTask.FromResult<Result<CanvasPage>>(SindriErrors.CanvasInvalid.With("Page id belongs to another board or card"));
                }

                version = existing.Version + 1;
                marked = existing.Marked;
            }

            _blobs[page.ContentHash] = [.. page.Blocks];
            var stored = page with { Version = version, Marked = marked, Removed = false, Blocks = [.. page.Blocks] };
            _pages[page.Id] = stored with { Blocks = [] };
            return ValueTask.FromResult(Results.Success(stored));
        }
    }

    public ValueTask<Result<CanvasPage?>> Get(CanvasId id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_pages.TryGetValue(id, out var meta))
            {
                return ValueTask.FromResult(Results.Success<CanvasPage?>(value: null));
            }

            if (meta.Removed)
            {
                return ValueTask.FromResult(Results.Success<CanvasPage?>(meta with { Blocks = [] }));
            }

            var blocks = _blobs.TryGetValue(meta.ContentHash, out var saved) ? saved : [];
            return ValueTask.FromResult(Results.Success<CanvasPage?>(meta with { Blocks = [.. blocks] }));
        }
    }

    public ValueTask<Result<IReadOnlyList<CanvasPage>>> List(BoardId board, BoardCardId? card, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            IReadOnlyList<CanvasPage> result =
            [
                .. _pages.Values
                    .Where(p => !p.Removed && p.Board == board && (card is null || p.Card == card))
                    .OrderByDescending(static p => p.Marked)
                    .ThenByDescending(static p => p.UpdatedAt)
                    .ThenBy(static p => p.Id.Value, StringComparer.Ordinal),
            ];
            return ValueTask.FromResult(Results.Success(result));
        }
    }

    public ValueTask<Result<CanvasPage>> Mark(CanvasId id, bool marked, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_pages.TryGetValue(id, out var existing) || existing.Removed)
            {
                return ValueTask.FromResult<Result<CanvasPage>>(SindriErrors.CanvasNotFound.With($"No page {id.Value}"));
            }

            var updated = existing with { Marked = marked };
            _pages[id] = updated;
            return ValueTask.FromResult(Results.Success(updated));
        }
    }

    public ValueTask<Result<CanvasPage>> Remove(CanvasId id, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_pages.TryGetValue(id, out var existing))
            {
                return ValueTask.FromResult<Result<CanvasPage>>(SindriErrors.CanvasNotFound.With($"No page {id.Value}"));
            }

            var removed = existing with { Removed = true, Blocks = [] };
            _pages[id] = removed;
            return ValueTask.FromResult(Results.Success(removed));
        }
    }
}
