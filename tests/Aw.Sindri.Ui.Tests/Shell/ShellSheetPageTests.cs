using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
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
