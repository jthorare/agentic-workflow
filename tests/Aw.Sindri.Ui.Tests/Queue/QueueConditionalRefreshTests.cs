using System.Collections;
using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Controls;
using Aw.Sindri.Ui.ViewModels.Queue;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Queue;

/// <summary>#2862: a refresh whose answer is the view it already shows (the client's 304) changes nothing and reads nothing more.</summary>
[Lane(TestLane.Unit)]
public sealed class QueueConditionalRefreshTests
{
    private static readonly Uri _api = new("http://127.0.0.1:7410/");
    private readonly FakeTimeProvider _clock = new(A.Noon);
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ItemSummaryView Item(string id) =>
        new(id, "Title " + id, "alpha", "new", Step: null, A.Noon.AddMinutes(-5), PrimaryAction: null, Actions: []);

    [Fact]
    public async Task A_second_answer_that_is_the_same_view_keeps_the_rows_and_does_not_read_closed_again()
    {
        _server.QueueSame = new QueueView(
            [new QueueGroupView("queued", [Item("ITM-1"), Item("ITM-2")], "Nothing is queued.")],
            Empty: null,
            new AsOfView(1, 1, A.Noon, Rebuilding: false, Stalled: false),
            Tag: "t1");
        var catalog = new CatalogViewModel(new FakeClipboard(), _clock);
        catalog.Show(_api, _server, (await _server.Commands(_api, Token)).Value);
        var queue = new QueueViewModel(_server, catalog, _clock);

        await queue.Refresh(_api, Token);
        var rows = queue.Groups.Single().Rows.ToList();
        var listed = _server.ListedStates.Count;
        await queue.Refresh(_api, Token);

        var again = queue.Groups.Single().Rows.ToList();
        Assert.Equal(rows.Count, again.Count);
        Assert.All(rows.Zip(again), pair => Assert.Same(pair.First, pair.Second));
        Assert.Equal(listed, _server.ListedStates.Count);
    }

    [Fact]
    public async Task The_same_view_is_not_drawn_again()
    {
        var items = new CountedItems(Item("ITM-1"));
        _server.QueueSame = new QueueView(
            [new QueueGroupView("queued", items, "Nothing is queued.")],
            Empty: null,
            new AsOfView(1, 1, A.Noon, Rebuilding: false, Stalled: false),
            Tag: "t1");
        var queue = new QueueViewModel(_server, await Catalog(), _clock);
        await queue.Refresh(_api, Token);
        var reads = items.Reads;

        await queue.Refresh(_api, Token);

        Assert.True(reads > 0);
        Assert.Equal(reads, items.Reads);
    }

    [Fact]
    public async Task A_read_of_the_same_view_still_ages_the_rows()
    {
        _server.QueueSame = new QueueView(
            [new QueueGroupView("queued", [Item("ITM-1")], "Nothing is queued.")],
            Empty: null,
            new AsOfView(1, 1, A.Noon, Rebuilding: false, Stalled: false),
            Tag: "t1");
        var catalog = new CatalogViewModel(new FakeClipboard(), _clock);
        catalog.Show(_api, _server, (await _server.Commands(_api, Token)).Value);
        var queue = new QueueViewModel(_server, catalog, _clock);

        await queue.Refresh(_api, Token);
        var row = queue.Groups.Single().Rows.Single();
        Assert.Equal("5m", row.Age);
        _clock.Advance(TimeSpan.FromMinutes(10));
        await queue.Refresh(_api, Token);

        Assert.Same(row, queue.Groups.Single().Rows.Single());
        Assert.Equal("15m", row.Age);
    }

    // A closed read that failed, in one half or both, is asked for again although the open queue didn't change.
    [Theory]
    [InlineData("done")]
    [InlineData(null)]
    public async Task A_closed_read_that_failed_is_asked_again_on_the_same_view(string? failing)
    {
        _server.QueueSame = Queued(Item("ITM-1"));
        _server.ListItemsBody = state => failing is null || string.Equals(state, failing, StringComparison.Ordinal) ? new RouteAnswer(HttpStatusCode.InternalServerError, "{}") : null;
        var queue = new QueueViewModel(_server, await Catalog(), _clock);
        await queue.Refresh(_api, Token);
        var listed = _server.ListedStates.Count;

        _server.ListItemsBody = null;
        await queue.Refresh(_api, Token);
        await queue.Refresh(_api, Token);

        Assert.Equal(listed + 2, _server.ListedStates.Count);
    }

    [Fact]
    public async Task A_catalog_that_arrives_after_the_rows_gives_them_their_action_on_the_same_view()
    {
        _server.QueueSame = Queued(Item("ITM-1") with { PrimaryAction = "RebuildViews" });
        var catalog = new CatalogViewModel(new FakeClipboard(), _clock);
        var queue = new QueueViewModel(_server, catalog, _clock);
        await queue.Refresh(_api, Token);
        var row = queue.Groups.Single().Rows.Single();
        Assert.False(row.HasPrimaryAction);

        catalog.Show(_api, _server, (await _server.Commands(_api, Token)).Value);
        await queue.Refresh(_api, Token);

        Assert.Same(row, queue.Groups.Single().Rows.Single());
        Assert.True(row.HasPrimaryAction);
    }

    // Counts how often the view's rows are walked: drawing a view walks them.
    private sealed class CountedItems(params ItemSummaryView[] items) : IReadOnlyList<ItemSummaryView>
    {
        public int Reads { get; private set; }

        public int Count => items.Length;

        public ItemSummaryView this[int index] => items[index];

        public IEnumerator<ItemSummaryView> GetEnumerator()
        {
            Reads++;
            return ((IEnumerable<ItemSummaryView>)items).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static QueueView Queued(params ItemSummaryView[] items) =>
        new([new QueueGroupView("queued", items, "Nothing is queued.")], Empty: null, new AsOfView(1, 1, A.Noon, Rebuilding: false, Stalled: false), Tag: "t1");

    private async Task<CatalogViewModel> Catalog()
    {
        var catalog = new CatalogViewModel(new FakeClipboard(), _clock);
        catalog.Show(_api, _server, (await _server.Commands(_api, Token)).Value);
        return catalog;
    }
}
