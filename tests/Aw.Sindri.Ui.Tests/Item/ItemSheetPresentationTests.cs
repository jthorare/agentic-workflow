using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Controls;
using Aw.Sindri.Ui.ViewModels.Item;
using Aw.Sindri.Ui.ViewModels.Queue;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Item;

/// <summary>
/// Item sheet presentation and screen-reader names (#3136): title leads in the sheet header with first-frame preview from
/// the list, plain empty states without the raw id, history rows in product words, and rows/buttons named by title.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ItemSheetPresentationTests
{
    private const string UnlistedItem = "ITM-0192a1b2c3d4e5f6a7b8c9d0e1f2a3ff";
    private static readonly Uri _api = new("http://127.0.0.1:7410/");
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeTimeProvider _clock = new(A.Noon);
    private readonly FakeSindriApi _server = new()
    {
        Catalog = RouteAnswer.Api("commands", "catalog"),
        QueueView = RouteAnswer.UiScenarios("queue", "extra-p4-waiting"),
        NeedsYouView = RouteAnswer.Api("needs-you", "empty"),
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<(ShellViewModel Shell, Task Run)> Connected()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        var run = shell.Run(Token);
        await ShellWait.Until(shell, run, () => shell.State == ShellState.Normal && !shell.Queue.IsLoading && shell.Queue.Total > 0, Token);
        return (shell, run);
    }

    private async Task<ItemSheetViewModel> Sheet()
    {
        var catalog = new CatalogViewModel(new FakeClipboard(), _clock);
        catalog.Show(_api, _server, (await _server.Commands(_api, Token)).Value);
        return new ItemSheetViewModel(_server, catalog, _clock);
    }

    // #3136 points 1 & 6: an item the list already holds shows its title and state on frame 1 with no skeleton.
    [Fact]
    public Task Opening_an_item_from_the_queue_shows_its_title_and_status_on_frame_one_without_a_skeleton() => UiThread.Run(async () =>
    {
        var (shell, run) = await Connected();
        var gate = _server.ItemGates[A.NewItem] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            shell.OpenItem(A.NewItem);

            Assert.Equal(("Try the queue", false, "Try the queue", A.NewItem), (shell.SheetTitle, shell.SheetTitleIsMono, shell.SheetName, shell.SheetSubject));
            Assert.Equal((false, true, false), (shell.Item.IsLoading, shell.Item.HasHeader, shell.Item.HasItem));
            Assert.Equal(("Try the queue", "New", "New for 5m", "agentic-workflow"), (shell.Item.Title, shell.Item.StateWord, shell.Item.StatusLine, shell.Item.Repo));

            gate.SetResult();
            await ShellWait.Until(shell, run, () => shell.Item.HasItem, Token);
            Assert.Equal((false, true, true, "Try the queue", false), (shell.Item.IsLoading, shell.Item.HasHeader, shell.Item.HasItem, shell.SheetTitle, shell.SheetTitleIsMono));
        }
        finally
        {
            _ = gate.TrySetResult();
        }
    }, Token);

    // #3136 point 1: an item opened without a queue row switches the header from the id to its title once read.
    [Fact]
    public Task Opening_an_item_not_in_the_queue_leads_with_its_title_once_read_and_notifies_the_sheet_header() => UiThread.Run(async () =>
    {
        _server.Items[UnlistedItem] = RouteAnswer.UiScenarios("items-id", "new");
        var (shell, run) = await Connected();
        var gate = _server.ItemGates[UnlistedItem] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var changed = new List<string>();
        try
        {
            shell.Navigate(new DeepLink(DeepLinkKind.Item, UnlistedItem));
            Assert.Equal((true, false, UnlistedItem, true), (shell.Item.IsLoading, shell.Item.HasHeader, shell.SheetTitle, shell.SheetTitleIsMono));

            shell.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);
            gate.SetResult();
            await ShellWait.Until(shell, run, () => shell.Item.HasItem, Token);
        }
        finally
        {
            _ = gate.TrySetResult();
        }

        Assert.Equal(("Try the queue", false, "Try the queue"), (shell.SheetTitle, shell.SheetTitleIsMono, shell.SheetName));
        Assert.Contains(nameof(ShellViewModel.SheetTitle), changed, StringComparer.Ordinal);
        Assert.Contains(nameof(ShellViewModel.SheetTitleIsMono), changed, StringComparer.Ordinal);
        Assert.Contains(nameof(ShellViewModel.SheetName), changed, StringComparer.Ordinal);
    }, Token);

    // #3136 point 2: empty states never repeat the 32-character item id.
    [Fact]
    public async Task Empty_decisions_and_requests_say_No_decisions_yet_and_No_requests_yet_without_the_raw_id()
    {
        _server.DecisionsByItem[A.NewItem] = new RouteAnswer(
            HttpStatusCode.OK,
            $$$"""{"decisions":[],"empty":"No decisions for {{{A.NewItem}}}.","asOf":{"cursor":5,"ledgerHead":5,"projectedAt":"2026-10-11T11:59:58.0000000Z","rebuilding":false,"stalled":false}}""");
        _server.RequestsByItem[A.NewItem] = new RouteAnswer(
            HttpStatusCode.OK,
            $$$"""{"requests":[],"empty":"No requests for {{{A.NewItem}}}.","asOf":{"cursor":5,"ledgerHead":5,"projectedAt":"2026-10-11T11:59:58.0000000Z","rebuilding":false,"stalled":false}}""");
        var sheet = await Sheet();

        await sheet.Open(_api, A.NewItem, Token);

        Assert.Equal(("No decisions yet.", "No requests yet."), (sheet.Needs.DecisionsEmpty, sheet.Needs.RequestsEmpty));
        Assert.DoesNotContain("ITM-", sheet.Needs.DecisionsEmpty, StringComparison.Ordinal);
        Assert.DoesNotContain("ITM-", sheet.Needs.RequestsEmpty, StringComparison.Ordinal);
    }

    // #3136 point 2: views stalled or rebuilding still show the served status sentence.
    [Fact]
    public async Task Stalled_views_keep_the_served_status_in_decisions_and_requests()
    {
        _server.DecisionsByItem[A.NewItem] = new RouteAnswer(
            HttpStatusCode.OK,
            """{"decisions":[],"empty":"Views are stalled at 5: run `sindri views rebuild`","asOf":{"cursor":5,"ledgerHead":6,"projectedAt":"2026-10-11T11:59:58.0000000Z","rebuilding":false,"stalled":true}}""");
        _server.RequestsByItem[A.NewItem] = new RouteAnswer(
            HttpStatusCode.OK,
            """{"requests":[],"empty":"Rebuilding views (cursor 2 of 6)…","asOf":{"cursor":2,"ledgerHead":6,"projectedAt":"2026-10-11T11:59:58.0000000Z","rebuilding":true,"stalled":false}}""");
        var sheet = await Sheet();

        await sheet.Open(_api, A.NewItem, Token);

        Assert.Equal("Views are stalled at 5: run `sindri views rebuild`", sheet.Needs.DecisionsEmpty);
        Assert.Equal("Rebuilding views (cursor 2 of 6)…", sheet.Needs.RequestsEmpty);
    }

    // #3136 point 3: history rows read in product words instead of raw event types and actors.
    [Fact]
    public async Task History_rows_read_in_product_words_instead_of_event_types_and_raw_actors()
    {
        _server.ItemTimelinePages[(A.NewItem, 0)] = new RouteAnswer(
            HttpStatusCode.OK,
            """{ "entries": [ """ +
            """{"sequence":1,"time":"2026-10-11T11:55:00.0000000Z","type":"item.created","actor":"human:prover","line":"Created: Try the queue"}, """ +
            """{"sequence":2,"time":"2026-10-11T11:55:01.0000000Z","type":"item.state-changed","actor":"service:host","line":"new → running"}, """ +
            """{"sequence":3,"time":"2026-10-11T11:55:02.0000000Z","type":"request.filed","actor":"session:mcp","line":"re-scope request filed"}, """ +
            """{"sequence":4,"time":"2026-10-11T11:55:03.0000000Z","type":"item.linked","actor":"human:cli","line":"Linked to ENG-1"}, """ +
            """{"sequence":5,"time":"2026-10-11T11:55:04.0000000Z","type":"custom.event","actor":"human:cli","line":"Something custom"}""" +
            """], "next": null, "asOf": {"cursor":5,"ledgerHead":5,"projectedAt":"2026-10-11T11:59:58.0000000Z","rebuilding":false,"stalled":false} }""");
        var sheet = await Sheet();

        await sheet.Open(_api, A.NewItem, Token);

        Assert.Equal(
            ["Created by you", "Status changed by Sindri", "Request filed by an agent session", "Linked by you", "custom.event by you"],
            sheet.Timeline.Select(r => r.Heading),
            StringComparer.Ordinal);
        Assert.Equal("11:55:00 Created by you: Created: Try the queue", sheet.Timeline[0].Name);
        Assert.DoesNotContain("item.created", sheet.Timeline[0].Name, StringComparison.Ordinal);
        Assert.DoesNotContain("human:", sheet.Timeline[0].Name, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("item.created", "human:mate", "Created by the Mate")]
    [InlineData("item.created", "remote:dev_1", "Created by a paired device")]
    [InlineData("session.usage", "session:cli", "Usage recorded by an agent session")]
    [InlineData("launch.session-reported", "service:host", "Session connected by Sindri")]
    public void History_headings_name_who_acted_in_product_words(string type, string actor, string expected) =>
        Assert.Equal(expected, Labels.TimelineHeading(type, actor));

    // #3136 point 5: the row and its open button are named by the title, not the raw id.
    [Fact]
    public void Item_row_and_open_button_are_named_by_the_title_not_the_raw_id()
    {
        var summary = new ItemSummaryView(A.NewItem, "Try the queue", "acme/app", "new", Step: null, A.Noon.AddMinutes(-5), PrimaryAction: null, Actions: []);
        var row = new ItemRowViewModel(summary, "queued", primaryAction: null, A.Noon);
        var changed = new List<string>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        Assert.Equal(("Open Try the queue", "Try the queue, New"), (row.OpenName, row.Name));
        Assert.DoesNotContain("ITM-", row.OpenName, StringComparison.Ordinal);
        Assert.DoesNotContain("ITM-", row.Name, StringComparison.Ordinal);

        row.Update(summary with { Title = "Renamed item" }, "queued", primaryAction: null, A.Noon);

        Assert.Equal(("Open Renamed item", "Renamed item, New"), (row.OpenName, row.Name));
        Assert.Contains(nameof(ItemRowViewModel.OpenName), changed, StringComparer.Ordinal);
    }

    // #3136 point 5: Load more is named by the item's title once known.
    [Fact]
    public async Task Load_more_button_is_named_by_the_item_title_not_the_raw_id()
    {
        var sheet = await Sheet();

        await sheet.Open(_api, A.NewItem, Token);

        Assert.Equal("Load more timeline for Try the queue", sheet.LoadMoreName);
    }
}
