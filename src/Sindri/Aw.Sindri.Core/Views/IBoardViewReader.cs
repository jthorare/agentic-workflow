using Aw.Kernel;

namespace Aw.Sindri.Core.Views;

/// <summary>Read rows and consistency marks for board operations without projector administration.</summary>
public interface IBoardViewReader : IViewLookup
{
    /// <summary>The row under <paramref name="key"/> in <paramref name="view"/> together with the projector state from the same read snapshot.</summary>
    /// <typeparam name="TRow">The row record.</typeparam>
    /// <param name="view">A <see cref="ViewNames"/> name.</param>
    /// <param name="key">The row's key.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The row (if any) and the projector state from one consistent read transaction.</returns>
    public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
        where TRow : class;

    /// <summary>Every row in <paramref name="view"/>, ordered by key.</summary>
    /// <typeparam name="TRow">The row record.</typeparam>
    /// <param name="view">A <see cref="ViewNames"/> name.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The rows.</returns>
    public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
        where TRow : class;

    /// <summary>The rows of <paramref name="view"/> whose keys sort after <paramref name="afterKey"/> and before <paramref name="beforeKey"/> (both exclusive), in descending key order, at most <paramref name="max"/>.</summary>
    /// <typeparam name="TRow">The row record.</typeparam>
    /// <param name="view">A <see cref="ViewNames"/> name.</param>
    /// <param name="afterKey">The lower bound (exclusive).</param>
    /// <param name="beforeKey">The upper bound (exclusive), or null for none.</param>
    /// <param name="max">The most rows to return.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The rows.</returns>
    public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view,
        string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
        where TRow : class;

    /// <summary>The rows of <paramref name="view"/> whose <paramref name="column"/> equals <paramref name="value"/>, ordered by key.</summary>
    /// <typeparam name="TRow">The row record.</typeparam>
    /// <param name="view">A <see cref="ViewNames"/> name.</param>
    /// <param name="column">The column to match; the view must index it (the requests and decisions views: item, state, repo; the needs-you view: item, repo, kind).</param>
    /// <param name="value">The value, in its wire form.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The rows, or SND-CLI-003 when <paramref name="view"/> doesn't index <paramref name="column"/>.</returns>
    public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
        where TRow : class;

    /// <summary>A mark of <paramref name="view"/>'s rows, read without reading them: two equal marks mean the rows are the same (a write or a removal moves it). It lets a reader tag an answer without reading the rows (#2852). It ends with ':' and the row count, so a reader can tell an empty view from the mark alone (#3883).</summary>
    /// <param name="view">A <see cref="ViewNames"/> name.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The mark; an empty view, or a views store that doesn't exist yet, has a mark too.</returns>
    public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken);
}
