using Aw.Sindri.Ui.Api.Search;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels.Palette;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Tests.Palette;

/// <summary>The matched letters, a pull request's tests, a link pasted outside the palette and the words of the approved picture (issue 6088).</summary>
public sealed partial class CommandPaletteSearchTests
{
    [Theory]
    [InlineData("Rate limit the export", "ratelimit", "Rate limit")]
    [InlineData("\u00dcber den Fluss", "\u00fcber", "\u00dcber")]
    [InlineData("\u0141\u00f3d\u017a depot", "\u0142\u00f3d\u017a", "\u0141\u00f3d\u017a")]
    [InlineData("cafe\u0301 menu", "cafe", "cafe\u0301")]
    [InlineData("\ud835\udd18nicode refund", "refund", "refund")]
    [InlineData("Refund twice: refund", "refund", "Refund")]
    [InlineData("Rate limit", "zebra", "")]
    [InlineData("Rate limit", "", "")]
    public void The_matched_letters_are_found_in_the_title_as_written(string title, string query, string marked)
    {
        var (start, length) = PaletteMatch.In(title, query);

        Assert.Equal(marked, title.Substring(start, length));
    }

    [Fact]
    public Task A_found_row_marks_the_typed_letters_and_is_read_as_before() => UiThread.Run(async () =>
    {
        _server.Found["export"] = _retry;
        var shell = await Shell();

        await Typed(shell, "export");

        var card = Row([.. shell.Palette.Entries], "card:crd_9");
        Assert.Equal("export", card.Title.Substring(card.MatchStart, card.MatchLength));
        Assert.StartsWith("#4469 Rate limit the export, ", card.Name, StringComparison.Ordinal);
    }, Token);

    [Theory]
    [InlineData("pass", "tests passed", false, false)]
    [InlineData("fail", "tests failed", false, true)]
    [InlineData("running", "tests running", true, false)]
    [InlineData("none", "open", false, false)]
    public Task A_pull_request_on_the_board_says_how_its_tests_went(string ci, string words, bool running, bool failed) => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = Pulls(12);
        var shell = await OnTheBoard(await Shell(BoardSamples.Card("crd_12", "In Review", "Retry", BoardSamples.Pr(12, ci: ci))));

        await Typed(shell, "zebra");

        var row = Row([.. shell.Palette.Entries], "pull:acme/app#12");
        Assert.Equal(("acme/app \u00b7 " + words, running, failed), (row.Detail, row.IsDotRunning, row.IsDotFailed));
    }, Token);

    // the words come from the last board read, and the board is read only while it is on screen
    [Fact]
    public Task Away_from_the_board_a_pull_request_says_no_tests() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = Pulls(12);
        var shell = await Shell(BoardSamples.Card("crd_12", "In Review", "Retry", BoardSamples.Pr(12, ci: "pass")));

        await Typed(shell, "zebra");

        Assert.Equal("acme/app \u00b7 open", Row([.. shell.Palette.Entries], "pull:acme/app#12").Detail);
    }, Token);

    [Theory]
    [InlineData("pass", "fail", "tests failed")]
    [InlineData("running", "pass", "tests running")]
    [InlineData("none", "pass", "tests passed")]
    public Task Every_card_of_a_pull_request_counts(string first, string second, string words) => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = Pulls(12);
        var shell = await OnTheBoard(await Shell(
            BoardSamples.Card("crd_12", "In Review", "Retry", BoardSamples.Pr(12, ci: first)),
            BoardSamples.Card("crd_13", "In Review", "Retry again", BoardSamples.Pr(12, ci: second))));

        await Typed(shell, "zebra");

        Assert.Equal("acme/app \u00b7 " + words, Row([.. shell.Palette.Entries], "pull:acme/app#12").Detail);
    }, Token);

    private static async Task<ShellViewModel> OnTheBoard(ShellViewModel shell)
    {
        shell.Palette.Close();
        _ = shell.OpenBoard();
        await shell.Board.CatchUp;
        shell.Palette.Open();
        return shell;
    }

    [Theory]
    [InlineData("https://example.com/acme/issue/eng-12/retry")]
    [InlineData("https://linear.app.example.com/acme/issue/eng-12/retry")]
    public Task An_issue_link_of_another_site_opens_nothing(string text) => UiThread.Run(async () =>
    {
        var shell = await Shell(BoardSamples.Card("crd_12", "In Review", "Retry", issue: "ENG-12"));
        shell.Palette.Close();

        shell.Palette.PasteLink(text);

        Assert.Null(shell.Board.SelectedCard);
    }, Token);

    [Fact]
    public Task A_pasted_text_over_2048_characters_opens_nothing() => UiThread.Run(async () =>
    {
        var shell = await Shell(BoardSamples.Card("crd_12", "In Review", "Retry", BoardSamples.Pr(12)));
        shell.Palette.Close();

        shell.Palette.PasteLink("https://github.com/acme/app/pull/12/" + new string('a', 2048));

        Assert.Null(shell.Board.SelectedCard);
    }, Token);

    [Fact]
    public Task A_link_pasted_outside_the_palette_opens_its_card() => UiThread.Run(async () =>
    {
        var shell = await Shell(BoardSamples.Card("crd_12", "In Review", "Retry", BoardSamples.Pr(12)));
        shell.Palette.Close();

        shell.Palette.PasteLink(" https://github.com/acme/app/pull/12/files\n");

        Assert.Equal((false, PageId.Work, "crd_12"), (shell.Palette.IsOpen, shell.CurrentPage, shell.Board.SelectedCard?.Id));
    }, Token);

    [Theory]
    [InlineData("https://github.com/other/lib/pull/12")]
    [InlineData("see https://github.com/acme/app/pull/12")]
    [InlineData("4469")]
    [InlineData(null)]
    public Task Any_other_paste_opens_nothing(string? text) => UiThread.Run(async () =>
    {
        var shell = await Shell(BoardSamples.Card("crd_12", "In Review", "Retry", BoardSamples.Pr(12)));
        shell.Palette.Close();

        shell.Palette.PasteLink(text);

        Assert.Equal((false, PageId.Agents, (string?)null), (shell.Palette.IsOpen, shell.CurrentPage, shell.Board.SelectedCard?.Id));
    }, Token);

    [Fact]
    public Task A_link_that_two_idle_cards_hold_shows_both_in_the_palette() => UiThread.Run(async () =>
    {
        var shell = await Shell(BoardSamples.Card("crd_10", "In Progress", "Again", issue: "GH-4469"));
        shell.Palette.Close();

        shell.Palette.PasteLink("https://github.com/acme/app/issues/4469");

        Assert.Equal((true, 2), (shell.Palette.IsOpen, shell.Palette.Entries.Count(e => e.HasDot)));
    }, Token);

    [Fact]
    public Task The_field_and_the_empty_answer_use_the_pictures_words() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        await Typed(shell, "Zebra crossing");

        Assert.Equal("Search, or paste a link", shell.Palette.Placeholder);
        Assert.Equal("Nothing has this name.", Assert.Single(shell.Palette.Sections).Heading);
    }, Token);
}
