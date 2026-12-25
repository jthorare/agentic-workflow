using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Palette;

/// <summary>The palette finds a card the board holds by its number (issue 6445) and opens it on the board.</summary>
[Lane(TestLane.Unit)]
public sealed class CommandPaletteCardTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> ShellWithABoard(params BoardCardView[] more)
    {
        _server.SeedBoards(BoardSamples.Board(
            [BoardSamples.Card("crd_9", "In Progress", "Rate limit the export", issue: "GH-4469"), .. more],
            [BoardSamples.PrOnly(BoardSamples.Pr(43, "Add the audit log"))],
            leftBehind: 0,
            BoardSamples.Github));
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(_store), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        for (var i = 0; i < 400 && shell.State != ShellState.Normal; i++)
        {
            await Task.Delay(5, Token);
        }

        _ = shell.OpenBoard();
        await shell.Board.CatchUp;
        shell.GoTo(PageId.Agents);
        shell.Palette.Open();
        return shell;
    }

    [Theory]
    [InlineData("4469")]
    [InlineData("#4469")]
    public Task A_cards_issue_number_finds_it_and_Enter_opens_it(string query) => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard();

        shell.Palette.Query = query;
        var found = Assert.Single(shell.Palette.Entries);
        await shell.Palette.Run(found, Token);

        Assert.Equal(("#4469 Rate limit the export", PageId.Work, "crd_9", false), (found.Label, shell.CurrentPage, shell.Board.SelectedCard?.Id, shell.Palette.IsOpen));
    }, Token);

    [Fact]
    public Task A_pull_requests_number_finds_its_card() => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard();

        shell.Palette.Query = "43";

        Assert.Equal(["#43 Add the audit log"], shell.Palette.Entries.Select(e => e.Label), StringComparer.Ordinal);
    }, Token);

    [Theory]
    [InlineData("43")]
    [InlineData("#43")]
    public Task A_number_typed_whole_comes_before_a_longer_one_that_contains_it(string query) => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard(BoardSamples.Card("crd_10", "In Progress", "Add a dry run", issue: "GH-143"));

        shell.Palette.Query = query;

        Assert.Equal("#43 Add the audit log", shell.Palette.Selected?.Label);
    }, Token);

    [Fact]
    public Task Words_without_a_number_list_no_card() => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard();

        shell.Palette.Query = "rate limit";

        Assert.DoesNotContain(shell.Palette.Entries, e => e.Label.Contains("Rate limit", StringComparison.Ordinal));
    }, Token);
}
