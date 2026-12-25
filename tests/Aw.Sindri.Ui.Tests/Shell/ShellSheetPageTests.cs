using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context.Concepts;
using Aw.Sindri.Ui.ViewModels.Context.Whole;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>A sheet belongs to the page it opened on (issues 2792, 3086): another page doesn't draw it, coming back does, and one nobody sees isn't read.</summary>
[Lane(TestLane.Unit)]
public sealed class ShellSheetPageTests
{
    private const string Session = "session/claude-code/aaaaaaaa-0000-4000-8000-000000000001";

    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DeepLink Link(string text) => DeepLink.TryParse(text, out var link) ? link : throw new InvalidOperationException(text);

    private async Task<ShellViewModel> Connected()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await ShellWait.Until(shell, () => shell.State == ShellState.Normal, Token);
        return shell;
    }

    [Theory]
    [InlineData("item/ITM-1")]
    [InlineData(Session)]
    public Task A_sheet_is_not_drawn_on_another_page_and_returns_with_its_own(string link) => UiThread.Run(async () =>
    {
        var shell = await Connected();
        shell.GoTo(PageId.Work);
        shell.Navigate(Link(link));
        var openedOn = shell.CurrentPage;

        shell.GoTo(PageId.Context);
        var away = (shell.IsSheetOpen, shell.IsSheetShown, shell.IsEdgeTabShown);
        shell.GoTo(openedOn);

        Assert.Equal((false, false, false), away);
        Assert.Equal((true, true), (shell.IsSheetOpen, shell.IsSheetShown));
    }, Token);

    [Fact]
    public Task A_closed_item_sheet_is_read_again_only_when_it_is_reopened() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        shell.Navigate(new DeepLink(DeepLinkKind.Item, A.NewItem));
        await ShellWait.Until(shell, () => shell.Item.HasItem && !shell.Item.IsLoading, Token);
        shell.CloseSheet();
        var read = _server.ItemCalls;

        await shell.Health.RefreshViews(shell.Health.ApiUrl()!, Token);
        var whileClosed = _server.ItemCalls;
        shell.ReopenSheet();
        await ShellWait.Until(shell, () => _server.ItemCalls > read, Token);

        Assert.Equal(read, whileClosed);
    }, Token);

    [Theory]
    [InlineData("item/ITM-1")]
    [InlineData(Session)]
    [InlineData("linear/ENG-12")]
    public Task A_sheet_is_not_read_on_another_page_and_is_read_again_on_return(string link) => UiThread.Run(async () =>
    {
        var shell = await Connected();
        int Reads() => _server.ItemCalls + _server.SessionCalls + _server.LinearIssueCalls;
        shell.GoTo(PageId.Work);
        shell.Navigate(Link(link));
        var openedOn = shell.CurrentPage;
        await ShellWait.Until(shell, () => Reads() > 0, Token);

        shell.GoTo(PageId.Context);
        var left = Reads();
        await shell.Health.RefreshViews(shell.Health.ApiUrl()!, Token);
        var away = Reads();
        shell.GoTo(openedOn);
        await ShellWait.Until(shell, () => Reads() > away, Token);

        Assert.Equal(left, away);
    }, Token);

    [Fact]
    public Task A_decision_whose_sheet_waits_on_another_page_is_not_accepted_from_Home() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        shell.ShowNeedsYou(new NeedsYouFeed([NeedsYouRows.Decision()], ""));
        shell.GoTo(PageId.Work);
        shell.Navigate(new DeepLink(DeepLinkKind.Decision, "DEC-1"));
        shell.GoTo(PageId.Home);

        var taken = shell.Press("A");
        await shell.Decision.Settled;

        Assert.False(taken);
        Assert.Empty(_server.DecideCalls);
    }, Token);

    [Fact]
    public Task Opening_a_sheet_on_another_page_asks_about_the_unsaved_issue_that_waits() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        shell.GoTo(PageId.Work);
        shell.Navigate(Link("linear/ENG-12"));
        await ShellWait.Until(shell, () => shell.IssueSheet.CanEdit, Token);
        shell.IssueSheet.CommentText = "Budget resets at midnight UTC: agreed.";
        shell.GoTo(PageId.Connections);

        shell.OpenSheet(new DeepLink(DeepLinkKind.Connection, "github"));
        var asked = (shell.IssueSheet.IsConfirmingDiscard, shell.IsIssueSheet, shell.IsSheetOpen, shell.CurrentPage);
        shell.IssueSheet.Discard();

        Assert.Equal((true, true, true, PageId.Work), asked);
        Assert.False(shell.IsSheetOpen);
    }, Token);

    [Fact]
    public Task A_waiting_page_sheet_with_changes_is_shown_and_asked_about_not_replaced() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        shell.GoTo(PageId.Context);
        var page = await PageSheet(shell);
        page.Name = "Checkout";
        shell.GoTo(PageId.Connections);

        shell.OpenSheet(new DeepLink(DeepLinkKind.Connection, "github"));

        Assert.Equal((true, true, true, PageId.Context), (shell.IsPageSheet, shell.IsSheetOpen, page.IsConfirmingDiscard, shell.CurrentPage));
        Assert.Same(page, shell.Context.PageSheet);
    }, Token);

    [Fact]
    public Task A_page_sheet_nothing_was_typed_in_gives_way() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        shell.GoTo(PageId.Context);
        _ = await PageSheet(shell);
        shell.GoTo(PageId.Connections);

        shell.OpenSheet(new DeepLink(DeepLinkKind.Connection, "github"));

        Assert.Equal((true, true), (shell.IsConnectionSheet, shell.IsSheetOpen));
    }, Token);

    [Fact]
    public Task A_Context_sheet_held_back_is_not_left_behind_unseen() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        shell.GoTo(PageId.Work);
        shell.Navigate(Link("linear/ENG-12"));
        await ShellWait.Until(shell, () => shell.IssueSheet.CanEdit, Token);
        shell.IssueSheet.CommentText = "Budget resets at midnight UTC: agreed.";
        shell.GoTo(PageId.Context);

        shell.Context.OpenAddSeveralPages(noConcept: false);
        var asked = shell.IssueSheet.IsConfirmingDiscard;
        shell.IssueSheet.KeepEditing();

        Assert.True(asked);
        Assert.Null(shell.Context.AddSeveralPages);
    }, Token);

    [Fact]
    public Task A_typed_add_several_pins_sheet_is_not_replaced_by_a_new_pin() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        shell.OpenPinSheet(new PinSheetOpen("api", Card: null, Pin: null, Pins: [], Several: true));
        var several = Assert.IsType<PinSeveralViewModel>(shell.PinSheetContent);
        several.Text = "Payments: how we take money";

        shell.OpenPinSheet(new PinSheetOpen("api", Card: null, Pin: null, Pins: []));

        Assert.Same(several, shell.PinSheetContent);
        Assert.True(several.IsConfirmingDiscard);
    }, Token);

    [Fact]
    public Task A_typed_decision_note_is_not_replaced() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        shell.ShowNeedsYou(new NeedsYouFeed([NeedsYouRows.Decision()], ""));
        shell.Navigate(new DeepLink(DeepLinkKind.Decision, "DEC-1"));
        shell.Decision.Note = "half written";
        shell.GoTo(PageId.Connections);

        shell.OpenSheet(new DeepLink(DeepLinkKind.Connection, "github"));

        Assert.Equal((true, true, "half written"), (shell.IsDecisionSheet, shell.IsSheetOpen, shell.Decision.Note));
    }, Token);

    [Fact]
    public Task A_typed_Add_project_form_is_not_started_over_by_its_own_link_from_elsewhere() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        shell.Navigate(DeepLink.ProjectAdd);
        shell.ProjectAdd.Name = "Kitchen";
        shell.GoTo(PageId.Home);

        shell.Navigate(DeepLink.ProjectAdd);

        Assert.Equal((true, "Kitchen"), (shell.IsSheetOpen, shell.ProjectAdd.Name));
    }, Token);

    private static async Task<PageSheetViewModel> PageSheet(ShellViewModel shell)
    {
        var sheet = new PageSheetViewModel(new FakePageWrites(), [], [], openConcept: null);
        shell.Context.Show(sheet);
        await sheet.OpenNew(Token);
        return sheet;
    }

    [Fact]
    public Task A_closed_sheets_edge_tab_shows_only_on_its_page() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        shell.GoTo(PageId.Work);
        shell.Navigate(Link("item/ITM-1"));
        shell.CloseSheet();

        var there = shell.IsEdgeTabShown;
        shell.GoTo(PageId.Context);
        var away = shell.IsEdgeTabShown;
        shell.GoTo(PageId.Work);

        Assert.Equal((true, false, true), (there, away, shell.IsEdgeTabShown));
    }, Token);

    [Fact]
    public Task A_review_link_closes_the_sheet_that_waits_over_Reviews() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        shell.GoTo(PageId.Reviews);
        shell.Navigate(Link("item/ITM-1"));
        shell.GoTo(PageId.Home);

        shell.Navigate(Link("reviews/acme/api/2071"));

        Assert.Equal((true, false), (shell.IsReviewPageShown, shell.IsSheetOpen));
    }, Token);

    [Fact]
    public Task Leaving_Work_closes_the_New_issue_dialog() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        shell.GoTo(PageId.Work);
        _ = shell.NewIssue.Open(Token);
        await ShellWait.Until(shell, () => shell.NewIssue.IsOpen, Token);

        shell.GoTo(PageId.Reviews);

        Assert.False(shell.NewIssue.IsOpen);
    }, Token);
}
