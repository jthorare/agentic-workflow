using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Search;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Palette;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Palette;

/// <summary>The palette finds pull requests and issues (issue 6088), names what it could not read, and offers a card when nothing is found.</summary>
[Lane(TestLane.Unit)]
public sealed class CommandPaletteSearchTests
{
    private static readonly SearchAnswer _retry = new(
        [new SearchPull("acme/app", 12, "Retry the upload", "https://github.com/acme/app/pull/12")],
        [new SearchIssue("ENG-12", "Retry budget", "In Progress", Url: null)],
        []);

    private readonly InMemoryEndpointRecords _records = new();
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Shell()
    {
        _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_9", "In Progress", "Rate limit the export", issue: "GH-4469")], [], leftBehind: 0, BoardSamples.Github));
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

    private static IEnumerable<string> Labels(ShellViewModel shell) => shell.Palette.Entries.Select(e => e.Label);

    [Fact]
    public Task Typed_words_list_pull_requests_and_issues_under_their_own_headings() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = _retry;
        var shell = await Shell();

        shell.Palette.Query = "zebra";

        Assert.Equal(["Pull requests", "Issues"], shell.Palette.Sections.Select(s => s.Heading), StringComparer.Ordinal);
        Assert.Equal(["#12 Retry the upload", "ENG-12 Retry budget"], Labels(shell), StringComparer.Ordinal);
        Assert.Equal(["acme/app", "In Progress"], shell.Palette.Entries.Select(e => e.Key), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task Enter_on_a_pull_request_opens_its_review_page() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = _retry;
        var shell = await Shell();
        shell.Palette.Query = "zebra";

        await shell.Palette.Run(shell.Palette.Entries.Single(e => string.Equals(e.Label, "#12 Retry the upload", StringComparison.Ordinal)), Token);

        Assert.Equal((PageId.Reviews, true, false), (shell.CurrentPage, shell.IsReviewPageShown, shell.Palette.IsOpen));
    }, Token);

    [Fact]
    public Task Enter_on_an_issue_opens_its_sheet() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = _retry;
        var shell = await Shell();
        shell.Palette.Query = "zebra";

        await shell.Palette.Run(shell.Palette.Entries.Single(e => string.Equals(e.Label, "ENG-12 Retry budget", StringComparison.Ordinal)), Token);

        Assert.Equal(("ENG-12", false), (shell.SheetSubject, shell.Palette.IsOpen));
    }, Token);

    [Fact]
    public Task Slow_answer_for_old_text_is_thrown_away() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = _retry;
        var shell = await Shell();
        _server.SearchGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shell.Palette.Query = "zebra";
        var gate = _server.SearchGate;
        _server.SearchGate = null;

        shell.Palette.Query = "export";
        gate.SetResult();
        await Until(() => _server.SearchesAnswered == 2);
        await Task.Delay(5, Token);   // the palette takes the late answer on the next turn

        Assert.DoesNotContain("#12 Retry the upload", Labels(shell), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task Choice_stays_on_the_same_row_when_more_results_arrive() => UiThread.Run(async () =>
    {
        _server.Found["export"] = _retry;
        var shell = await Shell();
        _server.SearchGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shell.Palette.Query = "export";
        var chosen = shell.Palette.Selected?.Id;

        _server.SearchGate.SetResult();
        await Until(() => shell.Palette.Entries.Any(e => e.Id.StartsWith("pull:", StringComparison.Ordinal)));

        Assert.Equal(("card:crd_9", "card:crd_9"), (chosen, shell.Palette.Selected?.Id));
    }, Token);

    [Fact]
    public Task Source_that_fails_is_named_and_the_rest_shows() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = _retry with { Issues = [], Failed = ["issues"] };
        var shell = await Shell();

        shell.Palette.Query = "zebra";

        Assert.Equal(("Couldn't read: issues", true), (shell.Palette.Unread, shell.Palette.HasUnread));
        Assert.Contains("#12 Retry the upload", Labels(shell), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task A_search_that_fails_names_both_and_the_cards_stay() => UiThread.Run(async () =>
    {
        _server.SearchFails = true;
        var shell = await Shell();

        shell.Palette.Query = "export";

        Assert.Equal("Couldn't read: pull requests, issues", shell.Palette.Unread);
        Assert.Contains("#4469 Rate limit the export", Labels(shell), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task A_failed_read_of_the_sessions_is_named() => UiThread.Run(async () =>
    {
        _server.SessionAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-HTTP-503", "not ready");

        var shell = await Shell();
        await Until(() => shell.Palette.HasUnread);

        Assert.Equal("Couldn't read: agents", shell.Palette.Unread);
    }, Token);

    [Fact]
    public Task Nothing_found_offers_a_card_with_this_title() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        shell.Palette.Query = "  Zebra crossing on the map ";
        var offered = Assert.Single(shell.Palette.Entries);
        await shell.Palette.Run(offered, Token);

        Assert.Equal(("Add a card: Zebra crossing on the map", PageId.Work, false), (offered.Label, shell.CurrentPage, shell.Palette.IsOpen));
        await Until(() => shell.Board.Columns.SelectMany(c => c.All).Any(c => string.Equals(c.DisplayTitle, "Zebra crossing on the map", StringComparison.Ordinal)));
    }, Token);

    [Fact]
    public Task No_card_is_offered_while_the_answer_is_on_its_way() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        _server.SearchGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        shell.Palette.Query = "zebra crossing";

        Assert.Empty(shell.Palette.Entries);
        _server.SearchGate.SetResult();
    }, Token);

    [Theory]
    [InlineData("zq")]
    [InlineData("https://github.com/acme/app/pull/999")]
    public Task Two_letters_and_a_link_are_no_title_for_a_card(string query) => UiThread.Run(async () =>
    {
        var shell = await Shell();

        shell.Palette.Query = query;

        Assert.DoesNotContain(shell.Palette.Entries, e => e.Label.StartsWith("Add a card", StringComparison.Ordinal));
    }, Token);

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 400 && !done(); i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(done());
    }
}
