using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Search;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Tests.Palette;

/// <summary>Ctrl+Enter's card and what it says without one, and the state a row's dot and words show (issue 6088).</summary>
public sealed partial class CommandPaletteSearchTests
{
    private static SearchAnswer Pulls(params int[] numbers) => new(
        [.. numbers.Select(n => new SearchPull("acme/app", n, "Zebra", "https://github.com/Acme/App/pull/" + n.ToString(System.Globalization.CultureInfo.InvariantCulture)))],
        [],
        ["issues"]);

    private static SearchAnswer Issue4469 => new([], [new SearchIssue("GH-4469", "Zebra", "Open", Url: null)], []);

    [Fact]
    public Task Ctrl_Enter_before_a_board_was_read_says_it_is_not_loaded() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = Pulls(12);
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, _clock, new Preferences(_store), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Until(() => shell.State == ShellState.Normal);
        shell.Palette.Open();
        await Typed(shell, "zebra");

        var shown = shell.Palette.ShowOnBoard(shell.Palette.Selected);

        Assert.Equal((false, Labels.PaletteNoBoard, true), (shown, shell.Palette.Notice, shell.Palette.IsOpen));
        Assert.Contains("Open the board (G B)", shell.Palette.Notice, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task The_line_of_Ctrl_Enter_goes_on_a_move_and_the_failed_source_stays() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = Pulls(12, 13);
        var shell = await Shell();
        await Typed(shell, "zebra");
        _ = shell.Palette.ShowOnBoard(shell.Palette.Selected);
        var (said, unread) = (shell.Palette.HasNotice, Notes(shell));

        shell.Palette.Move(1);

        Assert.True(said);
        Assert.Equal([("Issues", Labels.PaletteIssuesUnread)], unread);
        Assert.False(shell.Palette.HasNotice);
        Assert.Equal([("Issues", Labels.PaletteIssuesUnread)], Notes(shell));
    }, Token);

    [Fact]
    public Task A_second_Ctrl_Enter_is_said_again() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = Pulls(12);
        var shell = await Shell();
        await Typed(shell, "zebra");
        _ = shell.Palette.ShowOnBoard(shell.Palette.Selected);
        var said = 0;
        shell.Palette.PropertyChanged += (_, e) =>
            said += e.PropertyName is "Announcement" && string.Equals(shell.Palette.Announcement, Labels.PaletteNotOnBoard, StringComparison.Ordinal) ? 1 : 0;

        _ = shell.Palette.ShowOnBoard(shell.Palette.Selected);

        Assert.Equal(1, said);
    }, Token);

    [Fact]
    public Task A_pull_request_link_is_matched_whatever_its_case() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = Pulls(12);
        var shell = await Shell(BoardSamples.Card("crd_12", "In Review", "Retry", BoardSamples.Pr(12)));
        await Typed(shell, "zebra");

        var shown = shell.Palette.ShowOnBoard(shell.Palette.Selected);

        Assert.Equal((true, "crd_12"), (shown, shell.Board.SelectedCard?.Id));
    }, Token);

    [Fact]
    public Task Of_two_cards_for_one_issue_the_one_with_an_agent_is_shown() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = Issue4469;
        var shell = await Shell(BoardSamples.Card("crd_10", "In Progress", "Again", sessions: 1, issue: "GH-4469"));
        await Typed(shell, "zebra");

        var shown = shell.Palette.ShowOnBoard(shell.Palette.Selected);

        Assert.Equal((true, "crd_10"), (shown, shell.Board.SelectedCard?.Id));
    }, Token);

    [Fact]
    public Task Of_two_idle_cards_for_one_issue_neither_is_picked_and_it_is_said() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = Issue4469;
        var shell = await Shell(BoardSamples.Card("crd_10", "In Progress", "Again", issue: "GH-4469"));
        await Typed(shell, "zebra");

        var shown = shell.Palette.ShowOnBoard(shell.Palette.Selected);

        Assert.Equal((false, Labels.PaletteManyCards), (shown, shell.Palette.Notice));
    }, Token);

    // why: the idle one stands first, so neither its place nor its linked session may decide
    [Fact]
    public Task Of_two_cards_with_sessions_the_one_at_work_is_shown() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = new SearchAnswer([], [new SearchIssue("GH-5000", "Zebra", "Open", Url: null)], []);
        var shell = await Shell(
            BoardSamples.Card("crd_10", "In Progress", "Idle", sessions: 1, issue: "GH-5000", working: 0),
            BoardSamples.Card("crd_11", "In Progress", "Busy", sessions: 1, issue: "GH-5000", working: 1));
        await Typed(shell, "zebra");

        var shown = shell.Palette.ShowOnBoard(shell.Palette.Selected);

        Assert.Equal((true, "crd_11"), (shown, shell.Board.SelectedCard?.Id));
    }, Token);

    [Fact]
    public Task Of_two_cards_with_sessions_the_one_whose_agent_is_starting_is_shown() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = new SearchAnswer([], [new SearchIssue("GH-5000", "Zebra", "Open", Url: null)], []);
        var held = new TaskCompletionSource<Result<CardWakeResult>>();
        _server.Wake = _ => held.Task;
        var shell = await Shell(
            BoardSamples.Card("crd_10", "In Progress", "Idle", sessions: 1, issue: "GH-5000", working: 0),
            BoardSamples.Card("crd_11", "In Progress", "Starting", sessions: 1, issue: "GH-5000", working: 0));
        var start = shell.Board.Columns.SelectMany(static c => c.All).Single(c => string.Equals(c.Id, "crd_11", StringComparison.Ordinal)).Start(Token);
        await Typed(shell, "zebra");

        var shown = shell.Palette.ShowOnBoard(shell.Palette.Selected);

        Assert.Equal((true, "crd_11"), (shown, shell.Board.SelectedCard?.Id));
        held.SetResult(new Error("SND-WAKE-099", ErrorKind.Unavailable, "not built"));
        await start;
    }, Token);

    [Theory]
    [InlineData("failed", "failed", false, false, true)]
    [InlineData("waiting", "waiting", false, true, false)]
    [InlineData("active", "running", true, false, false)]
    [InlineData("quiet", "In Progress", false, false, false)]
    public Task A_cards_dot_and_words_follow_its_state(string tone, string word, bool running, bool waiting, bool failed) => UiThread.Run(async () =>
    {
        var shell = await Shell(BoardSamples.Card("crd_10", "In Progress", "Zebra crossing") with { Status = new CardStatusView(word, tone, word) });

        shell.Palette.Query = "zebra";

        var row = Row([.. shell.Palette.Entries], "card:crd_10");
        Assert.Equal((running, waiting, failed), (row.IsDotRunning, row.IsDotWaiting, row.IsDotFailed));
        Assert.EndsWith(word, row.Detail, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task A_card_whose_agent_is_starting_says_so() => UiThread.Run(async () =>
    {
        var held = new TaskCompletionSource<Result<CardWakeResult>>();
        _server.Wake = _ => held.Task;
        var shell = await Shell();
        var card = shell.Board.Columns.SelectMany(static c => c.All).Single(c => string.Equals(c.Id, "crd_9", StringComparison.Ordinal));
        var start = card.Start(Token);

        shell.Palette.Query = "rate limit";

        var row = Row([.. shell.Palette.Entries], "card:crd_9");
        Assert.True(row.IsDotRunning);
        Assert.EndsWith(Labels.BoardStartingAgent, row.Detail, StringComparison.Ordinal);
        held.SetResult(new Error("SND-WAKE-099", ErrorKind.Unavailable, "not built"));
        await start;
    }, Token);

    [Fact]
    public Task A_card_knows_the_session_of_its_run_and_of_its_rail() => UiThread.Run(async () =>
    {
        var run = new BoardCardRunSummaryView("run_1", "build", "running", LaunchSession: "claude-code/run");
        var shell = await Shell(BoardSamples.Card("crd_10", "In Progress", "Again") with { LatestRun = run });
        var card = shell.Board.Columns.SelectMany(static c => c.All).Single(c => string.Equals(c.Id, "crd_10", StringComparison.Ordinal));
        card.RailSession = "claude-code/rail";

        Assert.True(card.HasSession("claude-code/run"));
        Assert.True(card.HasSession("claude-code/rail"));
        Assert.False(card.HasSession(string.Empty));
    }, Token);

    [Fact]
    public Task Text_from_outside_is_cleaned_before_it_is_drawn() => UiThread.Run(async () =>
    {
        _server.Found["zebra"] = new SearchAnswer([new SearchPull("acme/app", 12, "Zebra\u202e", Url: null)], [new SearchIssue("ENG-1", "Zebra\u202e", "Open\u202e", Url: null)], []);
        var shell = await Shell();

        await Typed(shell, "zebra");

        Assert.All(shell.Palette.Entries, e => Assert.DoesNotContain("\u202e", e.Label + e.Title + e.Detail + e.Name, StringComparison.Ordinal));
    }, Token);
}
