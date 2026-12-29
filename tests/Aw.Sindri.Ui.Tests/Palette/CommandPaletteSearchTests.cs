using System.Net;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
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
public sealed partial class CommandPaletteSearchTests
{
    private static readonly SearchAnswer _retry = new(
        [new SearchPull("acme/app", 12, "Retry the upload", "https://github.com/acme/app/pull/12")],
        [new SearchIssue("ENG-12", "Retry budget", "In Progress", Url: null)],
        []);

    private readonly InMemoryEndpointRecords _records = new();
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private readonly FakeTimeProvider _clock = new(A.Noon);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // types, then lets the palette's short wait pass
    private async Task Typed(ShellViewModel shell, string text)
    {
        shell.Palette.Query = text;
        _clock.Advance(CommandPaletteViewModel.SearchDelay);
        await Task.Delay(5, Token);
    }

    private async Task<ShellViewModel> Shell(params BoardCardView[] more)
    {
        _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_9", "In Progress", "Rate limit the export", issue: "GH-4469"), .. more], [], leftBehind: 0, BoardSamples.Github));
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(_store), new FakeClipboard());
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

    private static IEnumerable<string> Shown(ShellViewModel shell) => shell.Palette.Entries.Select(e => e.Label);

    [Fact]
    public Task Typed_words_list_pull_requests_and_issues_under_their_own_headings() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = _retry;
        var shell = await Shell();

        await Typed(shell, "zebra");

        Assert.Equal(["Pull requests", "Issues", "Add"], shell.Palette.Sections.Select(s => s.Heading), StringComparer.Ordinal);
        Assert.Equal(["#12 Retry the upload", "ENG-12 Retry budget", "Add a card \"zebra\""], Shown(shell), StringComparer.Ordinal);
        Assert.Equal(["#12", "ENG-12"], shell.Palette.Entries.Take(2).Select(e => e.Tag), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task Text_over_sindris_limit_is_not_searched_and_nothing_is_called_unread() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        await Typed(shell, new string('a', 501));

        Assert.Empty(_server.SearchQueries);
        Assert.Empty(Notes(shell));
    }, Token);

    [Fact]
    public Task Text_over_the_limit_offers_no_card_and_says_why_nothing_was_searched() => UiThread.Run(async () =>
    {
        const string why = "Too long to search: 500 characters at most";
        var shell = await Shell();

        await Typed(shell, new string('a', 501));

        Assert.Empty(Shown(shell));
        Assert.Equal((true, why, why), (shell.Palette.IsEmpty, shell.Palette.NoMatches, shell.Palette.Announcement));

        await Typed(shell, "zebra");

        Assert.Equal("Nothing matches", shell.Palette.NoMatches);
    }, Token);

    [Fact]
    public Task Enter_on_a_pull_request_opens_its_review_page() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = _retry;
        var shell = await Shell();
        await Typed(shell, "zebra");

        await shell.Palette.Run(shell.Palette.Entries.Single(e => string.Equals(e.Label, "#12 Retry the upload", StringComparison.Ordinal)), Token);

        Assert.Equal((PageId.Reviews, true, false), (shell.CurrentPage, shell.IsReviewPageShown, shell.Palette.IsOpen));
    }, Token);

    [Fact]
    public Task Enter_on_an_issue_opens_its_sheet() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = _retry;
        var shell = await Shell();
        await Typed(shell, "zebra");

        await shell.Palette.Run(shell.Palette.Entries.Single(e => string.Equals(e.Label, "ENG-12 Retry budget", StringComparison.Ordinal)), Token);

        Assert.Equal(("ENG-12", false), (shell.SheetSubject, shell.Palette.IsOpen));
    }, Token);

    [Fact]
    public Task Slow_answer_for_old_text_is_thrown_away() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = _retry;
        _server.Found["export"] = new SearchAnswer([new SearchPull("acme/app", 7, "Export to CSV", Url: null)], [], []);
        _server.IgnoreCancellation = true;   // an answer that comes back although it was called off
        var shell = await Shell();
        var gate = _server.SearchGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Typed(shell, "zebra");
        _server.SearchGate = null;

        await Typed(shell, "export");
        gate.SetResult();
        await Until(() => _server.SearchesAnswered == 2);
        await Task.Delay(5, Token);   // the palette takes the late answer on the next turn

        Assert.Contains("#7 Export to CSV", Shown(shell), StringComparer.Ordinal);
        Assert.DoesNotContain("#12 Retry the upload", Shown(shell), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task Keys_typed_quickly_send_one_request() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        shell.Palette.Query = "zeb";
        shell.Palette.Query = "zebr";
        await Typed(shell, "zebra");

        Assert.Equal(["zebra"], _server.SearchQueries, StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task The_next_key_calls_off_the_request_on_its_way() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        _server.SearchGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Typed(shell, "zebra");

        shell.Palette.Query = "zebras";

        Assert.True(Assert.Single(_server.SearchTokens).IsCancellationRequested);
    }, Token);

    [Fact]
    public Task Found_rows_stay_until_the_new_ones_arrive() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = _retry;
        var shell = await Shell();
        await Typed(shell, "zebra");

        shell.Palette.Query = "retry";
        var narrowed = Shown(shell);
        shell.Palette.Query = "retry the";

        Assert.Contains("#12 Retry the upload", narrowed, StringComparer.Ordinal);
        Assert.Contains("#12 Retry the upload", Shown(shell), StringComparer.Ordinal);
        Assert.DoesNotContain("ENG-12 Retry budget", Shown(shell), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task An_old_row_that_does_not_match_the_new_text_is_not_selected() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = _retry with { Failed = ["issues"] };
        var shell = await Shell();
        await Typed(shell, "zebra");

        shell.Palette.Query = "eng-55";

        Assert.NotEqual("#12 Retry the upload", shell.Palette.Selected?.Label);
        Assert.DoesNotContain("#12 Retry the upload", Shown(shell), StringComparer.Ordinal);
        Assert.DoesNotContain(shell.Palette.Sections, s => s.HasNote);
    }, Token);

    [Fact]
    public Task A_refused_title_is_named_on_the_form_that_holds_a_draft() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        var column = shell.Board.Columns[0];
        column.BeginAddCard();
        column.NewCardTitle = "half typed";
        await Typed(shell, "zebra crossing");
        _server.BoardWriteError = new Error("SND-BOARD-500", ErrorKind.Conflict, "add refused");

        await shell.Palette.Run(Assert.Single(shell.Palette.Entries), Token);
        await Until(() => shell.Board.Columns[0].AddProblem.Length > 0);

        Assert.Equal("half typed", shell.Board.Columns[0].NewCardTitle);
        Assert.Contains("zebra crossing", shell.Board.Columns[0].AddProblem, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task A_draft_in_the_first_columns_form_is_kept() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        var column = shell.Board.Columns[0];
        column.BeginAddCard();
        column.NewCardTitle = "half typed";

        await Typed(shell, "zebra crossing");
        await shell.Palette.Run(Assert.Single(shell.Palette.Entries), Token);
        await Until(() => shell.Board.Columns.SelectMany(c => c.All).Any(c => string.Equals(c.DisplayTitle, "zebra crossing", StringComparison.Ordinal)));

        Assert.Equal((true, "half typed"), (shell.Board.Columns[0].IsAddingCard, shell.Board.Columns[0].NewCardTitle));
    }, Token);

    [Fact]
    public Task No_card_is_offered_when_a_source_failed() => UiThread.Run(async () =>
    {
        _server.SearchFails = true;
        var shell = await Shell();

        await Typed(shell, "zebra crossing");

        Assert.Empty(shell.Palette.Entries);
    }, Token);

    [Fact]
    public Task Choice_stays_on_the_same_row_when_more_results_arrive() => UiThread.Run(async () =>
    {
        _server.Found["export"] = _retry;
        var shell = await Shell();
        _server.SearchGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Typed(shell, "export");
        var chosen = shell.Palette.Selected?.Id;

        _server.SearchGate.SetResult();
        await Until(() => shell.Palette.Entries.Any(e => e.Id.StartsWith("pull:", StringComparison.Ordinal)));

        Assert.Equal(("card:crd_9", "card:crd_9"), (chosen, shell.Palette.Selected?.Id));
    }, Token);

    [Fact]
    public Task A_key_typed_further_selects_its_own_row_before_and_after_the_answer() => UiThread.Run(async () =>
    {
        SearchIssue longer = new("ENG-120", "Retry budget", "Todo", Url: null), exact = new("ENG-12", "Retry budget", "Todo", Url: null);
        _server.Found["eng-1"] = new SearchAnswer([], [longer, exact], []);
        _server.Found["eng-12"] = new SearchAnswer([], [exact, longer], []);
        var shell = await Shell();
        await Typed(shell, "eng-1");
        _server.SearchGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await Typed(shell, "eng-12");
        var before = shell.Palette.Selected?.Id;
        _server.SearchGate.SetResult();
        await Until(() => _server.SearchesAnswered == 2);
        await Task.Delay(5, Token);

        Assert.Equal(("issue:ENG-12", "issue:ENG-12"), (before, shell.Palette.Selected?.Id));
    }, Token);

    [Fact]
    public Task A_card_stored_without_its_notes_is_not_said_to_be_missing() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        var column = shell.Board.Columns[0];
        column.BeginAddCard();
        column.NewCardTitle = "half typed";
        await Typed(shell, "zebra " + new string('x', 320));   // longer than a title, so the rest goes to the notes
        _server.DetailsError = new Error("SND-BOARD-500", ErrorKind.Conflict, "notes refused");

        await shell.Palette.Run(Assert.Single(shell.Palette.Entries), Token);
        await Until(() => shell.Board.Columns[0].AddProblem.Length > 0);

        Assert.StartsWith("Added \"zebra", shell.Board.Columns[0].AddProblem, StringComparison.Ordinal);
        Assert.Equal("half typed", shell.Board.Columns[0].NewCardTitle);
    }, Token);

    [Fact]
    public Task A_selected_found_row_stays_when_the_agents_arrive() => UiThread.Run(async () =>
    {
        _server.Found["private"] = new SearchAnswer([new SearchPull("acme/app", 12, "Keep it private", Url: null)], [], []);
        var shell = await Shell();
        shell.Palette.Close();
        _server.SessionsGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shell.Palette.Open();
        await Typed(shell, "private");
        var before = shell.Palette.Selected?.Id;

        _server.SessionsGate.SetResult();
        await Until(() => Shown(shell).Contains("private title", StringComparer.Ordinal));

        Assert.Equal(("pull:acme/app#12", "pull:acme/app#12"), (before, shell.Palette.Selected?.Id));
    }, Token);

    [Fact]
    public Task A_found_row_chosen_with_the_arrows_is_held_when_the_answer_lands() => UiThread.Run(async () =>
    {
        SearchIssue longer = new("ENG-120", "Retry budget", "Todo", Url: null), exact = new("ENG-12", "Retry budget", "Todo", Url: null);
        _server.Found["eng-1"] = new SearchAnswer([], [longer, exact], []);
        _server.Found["eng-12"] = new SearchAnswer([], [exact, longer], []);
        var shell = await Shell();
        await Typed(shell, "eng-1");
        _server.SearchGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Typed(shell, "eng-12");

        shell.Palette.Move(1);
        _server.SearchGate.SetResult();
        await Until(() => _server.SearchesAnswered == 2);
        await Task.Delay(5, Token);

        Assert.Equal("issue:ENG-120", shell.Palette.Selected?.Id);
    }, Token);

    [Fact]
    public Task Source_that_fails_is_named_and_the_rest_shows() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = _retry with { Issues = [], Failed = ["issues"] };
        var shell = await Shell();

        await Typed(shell, "zebra");

        Assert.Equal([("Issues", Labels.PaletteIssuesUnread)], Notes(shell));
        Assert.Contains("#12 Retry the upload", Shown(shell), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task A_search_that_fails_names_both_and_the_cards_stay() => UiThread.Run(async () =>
    {
        _server.SearchFails = true;
        var shell = await Shell();

        await Typed(shell, "export");

        Assert.Equal([("Pull requests", Labels.PalettePullsUnread), ("Issues", Labels.PaletteIssuesUnread)], Notes(shell));
        Assert.Contains("#4469 Rate limit the export", Shown(shell), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task A_failed_read_of_the_sessions_is_named() => UiThread.Run(async () =>
    {
        _server.SessionAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-HTTP-503", "not ready");

        var shell = await Shell();
        await Until(() => Notes(shell).Count > 0);

        Assert.Equal([("Agents at work", Labels.PaletteAgentsUnread)], Notes(shell));
    }, Token);

    [Fact]
    public Task Nothing_found_offers_a_card_with_this_title() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        await Typed(shell, "  Zebra crossing on the map ");
        var offered = Assert.Single(shell.Palette.Entries);
        await shell.Palette.Run(offered, Token);

        Assert.Equal(("Add a card to " + shell.Board.BoardName + ": Zebra crossing on the map", PageId.Work, false), (offered.Label, shell.CurrentPage, shell.Palette.IsOpen));
        await Until(() => shell.Board.Columns.SelectMany(c => c.All).Any(c => string.Equals(c.DisplayTitle, "Zebra crossing on the map", StringComparison.Ordinal)));
    }, Token);

    [Fact]
    public Task No_card_is_offered_while_the_answer_is_on_its_way() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        _server.SearchGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await Typed(shell, "zebra crossing");

        Assert.Equal((0, false), (shell.Palette.Entries.Count, shell.Palette.IsEmpty));   // and no "Nothing matches" yet
        _server.SearchGate.SetResult();
    }, Token);

    [Theory]
    [InlineData("zq")]
    [InlineData("https://github.com/acme/app/pull/999")]
    public Task Two_letters_and_a_link_are_no_title_for_a_card(string query) => UiThread.Run(async () =>
    {
        var shell = await Shell();

        await Typed(shell, query);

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
