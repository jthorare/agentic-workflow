using Aw.Kernel;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Tests.Views;

/// <summary>Wraps an <see cref="IViewReader"/> and records every read call and returned row count.</summary>
/// <param name="inner">The underlying view reader.</param>
/// <param name="calls">Receives one entry per Get, GetSnapshot, List, Range, RangeDescending, or Where call.</param>
internal sealed class CountingViewReader(IViewReader inner, List<CountingViewReader.ReadCall> calls) : IViewReader
{
    internal sealed record ReadCall(string View, string Method, int Rows);

    public async ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
        where TRow : class
    {
        var result = await inner.Get<TRow>(view, key, cancellationToken);
        calls.Add(new ReadCall(view, "Get", result.IsSuccess && result.Value is not null ? 1 : 0));
        return result;
    }

    public async ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
        where TRow : class
    {
        var result = await inner.GetSnapshot<TRow>(view, key, cancellationToken);
        calls.Add(new ReadCall(view, "GetSnapshot", result.IsSuccess && result.Value.Row is not null ? 1 : 0));
        return result;
    }

    public async ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
        where TRow : class => Count(view, "List", await inner.List<TRow>(view, cancellationToken));

    public async ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
        where TRow : class => Count(view, "Range", await inner.Range<TRow>(view, afterKey, beforeKey, max, cancellationToken));

    public async ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
        where TRow : class => Count(view, "Range", await inner.RangeDescending<TRow>(view, afterKey, beforeKey, max, cancellationToken));

    public async ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
        where TRow : class => Count(view, "Where", await inner.Where<TRow>(view, column, value, cancellationToken));

    public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) => inner.Mark(view, cancellationToken);

    public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => inner.State(cancellationToken);

    private Result<IReadOnlyList<TRow>> Count<TRow>(string view, string method, Result<IReadOnlyList<TRow>> result)
    {
        calls.Add(new ReadCall(view, method, result.IsSuccess ? result.Value.Count : 0));
        return result;
    }
}
