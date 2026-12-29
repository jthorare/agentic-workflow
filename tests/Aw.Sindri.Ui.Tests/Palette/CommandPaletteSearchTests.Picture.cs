using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Search;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Tests.Palette;

/// <summary>What the approved picture shows besides the rows, and the work a search does over 1,000 cards (issue 6088).</summary>
public sealed partial class CommandPaletteSearchTests
{
    private static List<(string Heading, string Note)> Notes(ShellViewModel shell) => [.. shell.Palette.Sections.Where(s => s.HasNote).Select(s => (s.Heading, s.Note))];

    [Fact]
    public Task Under_found_rows_a_card_with_the_typed_words_can_be_added() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        await Typed(shell, "Rate limit");

        var offer = shell.Palette.Entries[^1];
        var board = shell.Board.BoardName;
        Assert.Equal(("Add a card \"Rate limit\"", "On the board " + board, false), (offer.Title, offer.Detail, offer.IsOffer));
        Assert.Equal("Add a card \"Rate limit\", On the board " + board, offer.Name);
        Assert.Equal(("Add", offer), (shell.Palette.Sections[^1].Heading, Assert.Single(shell.Palette.Sections[^1].Entries)));
        Assert.Equal("card:crd_9", shell.Palette.Selected?.Id);
        await shell.Palette.Run(offer, Token);
        await Until(() => shell.Board.Columns.SelectMany(c => c.All).Any(c => string.Equals(c.DisplayTitle, "Rate limit", StringComparison.Ordinal)));
    }, Token);

    [Theory]
    [InlineData("4469")]
    [InlineData("#4469")]
    [InlineData("gh-4469")]
    public Task A_number_or_a_key_is_no_title_for_a_card(string query) => UiThread.Run(async () =>
    {
        var shell = await Shell();

        shell.Palette.Query = query;

        Assert.DoesNotContain(shell.Palette.Entries, e => e.NewCardTitle is not null);
    }, Token);

    [Fact]
    public Task With_nothing_found_the_offer_is_a_button_whose_name_begins_with_its_words() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        await Typed(shell, "Zebra crossing");

        var offer = Assert.Single(shell.Palette.Entries);
        Assert.Equal((true, "Add a card with this title"), (offer.IsOffer, offer.Title));
        Assert.Equal("Add a card with this title: Zebra crossing, on the board " + shell.Board.BoardName, offer.Name);
        Assert.Same(offer, shell.Palette.Selected);
    }, Token);

    [Fact]
    public Task A_source_that_failed_is_said_in_its_own_group_and_heard() => UiThread.Run(async () =>
    {
        _server.Found["export"] = _retry with { Issues = [], Failed = ["issues"] };
        var shell = await Shell();

        await Typed(shell, "export");

        Assert.Equal(["Cards", "Pull requests", "Issues", "Add"], shell.Palette.Sections.Select(s => s.Heading), StringComparer.Ordinal);
        Assert.Empty(shell.Palette.Sections[2].Entries);
        Assert.EndsWith(Labels.PaletteIssuesUnread, shell.Palette.Announcement, StringComparison.Ordinal);
    }, Token);

    [Theory]
    [InlineData("running", "step 3 of 6")]
    [InlineData("asking", "waiting on you")]
    public Task An_agent_on_a_card_says_the_board_and_its_step(string state, string words) => UiThread.Run(async () =>
    {
        var sessions = await _server.Sessions(new Uri("http://127.0.0.1:1"), new SessionQuery(), Token);
        var row = sessions.Value.Sessions.First(s => string.Equals(s.State, state, StringComparison.Ordinal));
        var status = new CardStatusView("Running", "active", "Running", Step: 3, Steps: 6);
        var shell = await OnTheBoard(await Shell(BoardSamples.Card("crd_10", "In Progress", "Add a dry run") with { Sessions = [row.Ref], Status = status }));

        await Until(() => shell.Palette.Entries.Any(e => string.Equals(e.Id, "agent:" + row.Ref, StringComparison.Ordinal) && e.Detail.EndsWith(words, StringComparison.Ordinal)));

        Assert.Equal(shell.Board.BoardName + " \u00b7 " + words, Row([.. shell.Palette.Entries], "agent:" + row.Ref).Detail);
    }, Token);

    // a disabled action ranks first: the offer must not be what Enter runs instead
    [Fact]
    public Task The_offer_under_found_rows_is_never_selected_by_itself() => UiThread.Run(async () =>
    {
        var shell = await Shell(BoardSamples.Card("crd_10", "In Progress", "Close item twice"));

        await Typed(shell, "close item");

        Assert.Equal("card:crd_10", shell.Palette.Selected?.Id);
        Assert.Equal("newcard:another", Assert.Single(shell.Palette.Sections[^1].Entries).Id);
    }, Token);

    [Fact]
    public Task Agents_that_arrive_late_leave_no_offer_selected() => UiThread.Run(async () =>
    {
        var sessions = await _server.Sessions(new Uri("http://127.0.0.1:1"), new SessionQuery(), Token);
        var repo = sessions.Value.Sessions.First(s => s.Repo is not null).Repo!;
        var shell = await Shell();
        shell.Palette.Close();
        _server.SessionsGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shell.Palette.Open();
        await Typed(shell, repo);
        Assert.Equal((0, false), (shell.Palette.Entries.Count, shell.Palette.IsEmpty));   // and no "Nothing matches" yet

        _server.SessionsGate.SetResult();
        await Until(() => shell.Palette.Entries.Any(e => e.Id.StartsWith("agent:", StringComparison.Ordinal)));

        Assert.StartsWith("agent:", shell.Palette.Selected?.Id, StringComparison.Ordinal);
    }, Token);

    // opens the palette over a read of the agents that the test ends, and types
    private async Task<ShellViewModel> TypedWhileTheAgentsAreRead(string query)
    {
        var shell = await Shell();
        shell.Palette.Close();
        _server.SessionsGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shell.Palette.Open();
        await Typed(shell, query);
        return shell;
    }

    [Fact]
    public Task The_button_waits_for_the_agents_and_shows_when_none_matches() => UiThread.Run(async () =>
    {
        var shell = await TypedWhileTheAgentsAreRead("Zebra crossing");
        Assert.Empty(shell.Palette.Entries);
        Assert.Equal([("Agents", "Still looking through the agents")], Notes(shell));
        Assert.EndsWith("Still looking through the agents", shell.Palette.Announcement, StringComparison.Ordinal);

        _server.SessionsGate!.SetResult();
        await Until(() => shell.Palette.Entries.Any(e => e.IsOffer));

        Assert.Empty(Notes(shell));
        Assert.Same(Assert.Single(shell.Palette.Entries), shell.Palette.Selected);
    }, Token);

    [Fact]
    public Task A_slow_read_shows_the_button_unselected_and_the_arrows_choose_it() => UiThread.Run(async () =>
    {
        var shell = await TypedWhileTheAgentsAreRead("Zebra crossing");

        _clock.Advance(TimeSpan.FromSeconds(2));
        await Until(() => shell.Palette.Entries.Any(e => e.IsOffer));

        var offer = Assert.Single(shell.Palette.Entries);
        Assert.Null(shell.Palette.Selected);
        Assert.Equal([("Agents", "Still looking through the agents")], Notes(shell));
        Assert.Equal("Add", shell.Palette.Sections.Single(s => s.Entries.Count > 0).Heading);   // not yet "Nothing has this name."
        Assert.Contains(offer.Name, shell.Palette.Announcement, StringComparison.Ordinal);
        shell.Palette.Move(1);
        Assert.Same(Assert.Single(shell.Palette.Entries), shell.Palette.Selected);
    }, Token);

    [Fact]
    public Task An_agent_that_arrives_after_the_button_is_shown_and_selected() => UiThread.Run(async () =>
    {
        var sessions = await _server.Sessions(new Uri("http://127.0.0.1:1"), new SessionQuery(), Token);
        var shell = await TypedWhileTheAgentsAreRead(sessions.Value.Sessions.First(s => s.Repo is not null).Repo!);
        _clock.Advance(TimeSpan.FromSeconds(2));
        await Until(() => shell.Palette.Entries.Any(e => e.IsOffer));

        _server.SessionsGate!.SetResult();
        await Until(() => shell.Palette.Entries.Any(e => e.Id.StartsWith("agent:", StringComparison.Ordinal)));

        Assert.StartsWith("agent:", shell.Palette.Selected?.Id, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task An_offer_chosen_with_the_arrows_stays_an_offer_when_an_agent_matches() => UiThread.Run(async () =>
    {
        var sessions = await _server.Sessions(new Uri("http://127.0.0.1:1"), new SessionQuery(), Token);
        var shell = await TypedWhileTheAgentsAreRead(sessions.Value.Sessions.First(s => s.Repo is not null).Repo!);
        _clock.Advance(TimeSpan.FromSeconds(2));
        await Until(() => shell.Palette.Entries.Any(e => e.IsOffer));
        shell.Palette.Move(1);

        _server.SessionsGate!.SetResult();
        await Until(() => shell.Palette.Entries.Any(e => e.Id.StartsWith("agent:", StringComparison.Ordinal)));

        Assert.NotNull(shell.Palette.Selected?.NewCardTitle);
    }, Token);

    [Fact]
    public Task Two_seconds_change_nothing_while_rows_show() => UiThread.Run(async () =>
    {
        var shell = await TypedWhileTheAgentsAreRead("Rate limit");
        var rows = shell.Palette.Entries;
        Assert.NotEmpty(rows);

        _clock.Advance(TimeSpan.FromSeconds(2));
        await Task.Delay(20, Token);   // the palette's wait ends on the next turn

        Assert.Same(rows, shell.Palette.Entries);
        _server.SessionsGate!.SetResult();
    }, Token);

    [Fact]
    public Task A_read_of_the_agents_that_fails_leaves_the_button_unselected() => UiThread.Run(async () =>
    {
        _server.SessionAnswer = RouteAnswer.Problem(System.Net.HttpStatusCode.ServiceUnavailable, "SND-HTTP-503", "not ready");
        var shell = await TypedWhileTheAgentsAreRead("Zebra crossing");
        Assert.Equal((0, false), (shell.Palette.Entries.Count, shell.Palette.IsEmpty));

        _server.SessionsGate!.SetResult();
        await Until(() => Notes(shell).Any(n => string.Equals(n.Note, Labels.PaletteAgentsUnread, StringComparison.Ordinal)));

        Assert.True(Assert.Single(shell.Palette.Entries).IsOffer);
        Assert.Null(shell.Palette.Selected);
    }, Token);

    [Fact]
    public Task A_pasted_link_does_not_wait_for_the_agents() => UiThread.Run(async () =>
    {
        var shell = await TypedWhileTheAgentsAreRead("https://github.com/acme/app/pull/999");

        Assert.Equal((0, true), (shell.Palette.Entries.Count, shell.Palette.IsEmpty));
        _server.SessionsGate!.SetResult();
    }, Token);

    [Fact]
    public Task Away_from_the_board_an_agents_row_says_no_step() => UiThread.Run(async () =>
    {
        var sessions = await _server.Sessions(new Uri("http://127.0.0.1:1"), new SessionQuery(), Token);
        var row = sessions.Value.Sessions.First(s => string.Equals(s.State, "running", StringComparison.Ordinal));
        var status = new CardStatusView("Running", "active", "Running", Step: 3, Steps: 6);
        var shell = await Shell(BoardSamples.Card("crd_10", "In Progress", "Add a dry run") with { Sessions = [row.Ref], Status = status });

        await Until(() => shell.Palette.Entries.Any(e => string.Equals(e.Id, "agent:" + row.Ref, StringComparison.Ordinal) && e.Detail.StartsWith(shell.Board.BoardName, StringComparison.Ordinal)));

        Assert.DoesNotContain("step 3 of 6", Row([.. shell.Palette.Entries], "agent:" + row.Ref).Detail, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task A_source_that_failed_is_not_said_again_at_each_arrow_press() => UiThread.Run(async () =>
    {
        _server.Found["export"] = _retry with { Issues = [], Failed = ["issues"] };
        var shell = await Shell();
        await Typed(shell, "export");

        shell.Palette.Move(1);

        Assert.DoesNotContain(Labels.PaletteIssuesUnread, shell.Palette.Announcement, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task A_title_that_ends_in_a_date_can_be_added() => UiThread.Run(async () =>
    {
        var shell = await Shell(BoardSamples.Card("crd_10", "In Progress", "Release 2026-12 notes"));

        await Typed(shell, "Release 2026-12");

        Assert.Contains(shell.Palette.Entries, e => string.Equals(e.NewCardTitle, "Release 2026-12", StringComparison.Ordinal));
    }, Token);

    // why: the work is counted, not timed. A row is made only for what is shown, and the board's cards are gathered once a key.
    [Fact]
    public Task A_search_over_1000_cards_makes_eight_rows_and_reads_the_cards_once() => UiThread.Run(async () =>
    {
        var shell = await Shell([.. Enumerable.Range(0, 1000).Select(i => BoardSamples.Card(
            "crd_x" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), "In Progress", "Export batch " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)))]);
        var (rows, reads) = (shell.Palette.CardRowsBuilt, shell.Palette.CardReads);

        shell.Palette.Query = "batch";

        Assert.Equal((8, 1), (shell.Palette.CardRowsBuilt - rows, shell.Palette.CardReads - reads));
        Assert.Equal(8, shell.Palette.Entries.Count(e => e.HasDot));
        Assert.Equal(PageId.Agents, shell.CurrentPage);
    }, Token);
}
