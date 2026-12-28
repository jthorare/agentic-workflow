using Aw.Kernel;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Tests.LinearIssues;

/// <summary>The 'items' and 'item-links' views, set by the test.</summary>
internal sealed class LinkedRows : IViewReader
{
    private readonly List<ItemRow> _items = [];
    private readonly List<ItemLinkRow> _links = [];

    public LinkedRows WithItem(ItemRow row)
    {
        _items.Add(row);
        return this;
    }

    public LinkedRows WithLink(ItemLinkRow row)
    {
        _links.Add(row);
        return this;
    }

    public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
        where TRow : class =>
        ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>(view switch
        {
            ViewNames.Items => [.. _items.Cast<TRow>()],
            ViewNames.ItemLinks => [.. _links.Cast<TRow>()],
            _ => [],
        }));

    public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
        where TRow : class => throw new NotSupportedException();

    public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
        where TRow : class => throw new NotSupportedException();

    public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
        where TRow : class => throw new NotSupportedException();

    public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
        where TRow : class => throw new NotSupportedException();

    public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
        where TRow : class => throw new NotSupportedException();

    public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) => throw new NotSupportedException();

    public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => throw new NotSupportedException();
}
