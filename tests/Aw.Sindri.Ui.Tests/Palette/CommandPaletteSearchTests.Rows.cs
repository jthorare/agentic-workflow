using Aw.Sindri.Ui.Api.Search;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Palette;

namespace Aw.Sindri.Ui.Tests.Palette;

/// <summary>A found row's second line, state dot and Ctrl+Enter, the typed key's order and the time to the rows (issue 6088).</summary>
public sealed partial class CommandPaletteSearchTests
{
    private static PaletteEntry Row(PaletteEntry[] entries, string id) => entries.Single(e => string.Equals(e.Id, id, StringComparison.Ordinal));

    [Fact]
    public Task A_row_says_its_state_in_words_under_its_title_and_has_a_dot() => UiThread.Run(async () =>
    {
        _server.Found["export"] = _retry;
        var shell = await Shell();

        await Typed(shell, "export");

        PaletteEntry[] rows = [.. shell.Palette.Entries];
        var (card, pull, issue) = (Row(rows, "card:crd_9"), Row(rows, "pull:acme/app#12"), Row(rows, "issue:ENG-12"));
        var board = shell.Board.BoardName;
        Assert.Equal(("Rate limit the export", "#4469", true), (card.Title, card.Tag, card.HasDot));
        Assert.StartsWith(board + " \u00b7 ", card.Detail, StringComparison.Ordinal);
        Assert.Equal("#4469 Rate limit the export, " + card.Detail.Replace(" \u00b7 ", ", ", StringComparison.Ordinal), card.Name);
        Assert.Equal(("Retry the upload", "#12", "acme/app \u00b7 open", true), (pull.Title, pull.Tag, pull.Detail, pull.HasDot));
        Assert.Equal("#12 Retry the upload, acme/app, open", pull.Name);
        Assert.Equal(("Retry budget", "ENG-12", "In Progress"), (issue.Title, issue.Tag, issue.Detail));
        Assert.Equal("ENG-12 Retry budget, In Progress", issue.Name);
    }, Token);

    [Fact]
    public Task A_command_has_no_dot_and_no_second_line() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        Assert.All(shell.Palette.Entries.Where(e => e.Page is not null), e => Assert.False(e.HasDot || e.HasDetail));
        Assert.Equal(Labels.PaletteKeys, shell.Palette.KeyHints);
    }, Token);

    [Fact]
    public Task Ctrl_Enter_on_an_issue_shows_the_card_that_holds_it() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = new SearchAnswer([], [new SearchIssue("GH-4469", "Zebra", "Open", Url: null)], []);
        var shell = await Shell();
        await Typed(shell, "zebra");

        var shown = shell.Palette.ShowOnBoard(shell.Palette.Selected);

        Assert.Equal((true, PageId.Work, "crd_9", false), (shown, shell.CurrentPage, shell.Board.SelectedCard?.Id, shell.Palette.IsOpen));
    }, Token);

    [Fact]
    public Task Ctrl_Enter_on_an_agent_shows_the_card_it_works_on() => UiThread.Run(async () =>
    {
        var sessions = await _server.Sessions(new Uri("http://127.0.0.1:1"), new SessionQuery(), Token);
        var asking = sessions.Value.Sessions.First(s => string.Equals(s.State, "asking", StringComparison.Ordinal));
        var shell = await Shell(BoardSamples.Card("crd_10", "In Progress", "Add a dry run") with { Sessions = [asking.Ref] });
        await Until(() => shell.Palette.Entries.Any(e => e.Id.StartsWith("agent:", StringComparison.Ordinal)));

        var shown = shell.Palette.ShowOnBoard(Row([.. shell.Palette.Entries], "agent:" + asking.Ref));

        Assert.Equal((true, "crd_10"), (shown, shell.Board.SelectedCard?.Id));
    }, Token);

    [Fact]
    public Task Ctrl_Enter_with_no_card_for_the_row_says_so_and_stays_open() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = _retry;
        var shell = await Shell();
        await Typed(shell, "zebra");

        var shown = shell.Palette.ShowOnBoard(shell.Palette.Selected);

        Assert.Equal((false, true, PageId.Agents), (shown, shell.Palette.IsOpen, shell.CurrentPage));
        Assert.Equal((Labels.PaletteNotOnBoard, Labels.PaletteNotOnBoard), (shell.Palette.Unread, shell.Palette.Announcement));
    }, Token);

    [Theory]
    [InlineData("eng-12")]
    [InlineData("https://linear.app/acme/issue/eng-12/retry-budget")]
    public Task The_issue_with_the_typed_key_stands_above_a_pull_request_that_names_it(string query) => UiThread.Run(async () =>
    {
        _server.Found[query] = new SearchAnswer(
            [new SearchPull("acme/app", 7, "Fix ENG-12 retries", "https://github.com/acme/app/pull/7")],
            [new SearchIssue("ENG-12", "Retry budget", "In Progress", Url: null)],
            []);
        var shell = await Shell();

        await Typed(shell, query);

        Assert.Equal(["issue:ENG-12", "pull:acme/app#7"], shell.Palette.Entries.Select(e => e.Id), StringComparer.Ordinal);
    }, Token);

    // why: the fake answers at once, so what is measured is the app's own wait, on the fake clock
    [Fact]
    public Task The_rows_show_within_100_ms_of_the_key_press() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = _retry;
        var shell = await Shell();
        var pressed = _clock.GetUtcNow();

        shell.Palette.Query = "zebra";
        for (var ms = 0; ms < 200 && shell.Palette.Entries.Count == 0; ms++)
        {
            _clock.Advance(TimeSpan.FromMilliseconds(1));
            await Task.Yield();
        }

        Assert.Equal(2, shell.Palette.Entries.Count);
        Assert.InRange(_clock.GetUtcNow() - pressed, TimeSpan.Zero, TimeSpan.FromMilliseconds(100));
    }, Token);
}
