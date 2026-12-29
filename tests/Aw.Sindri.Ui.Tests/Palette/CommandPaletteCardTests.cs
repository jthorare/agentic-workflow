using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Palette;

/// <summary>The palette finds the work too (issues 6445, 6088): a card the board holds, by number, words or pasted link, and the agents.</summary>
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
    public Task Words_of_a_title_find_its_card() => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard();

        shell.Palette.Query = "rate limit";

        Assert.Contains("#4469 Rate limit the export", shell.Palette.Entries.Select(e => e.Label), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task Two_letters_list_no_card() => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard();

        shell.Palette.Query = "ra";

        Assert.DoesNotContain(shell.Palette.Entries, e => e.Label.Contains("Rate limit", StringComparison.Ordinal));
    }, Token);

    [Fact]
    public Task A_pasted_pull_request_link_finds_its_card() => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard();

        shell.Palette.Query = "https://github.com/acme/app/pull/43/files";

        Assert.Equal(["#43 Add the audit log"], shell.Palette.Entries.Select(e => e.Label), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task Nothing_typed_lists_the_agents_at_work_the_waiting_one_first() => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard();

        await AgentsListed(shell);
        var agents = shell.Palette.Sections[^1];   // after the commands, so their rows don't move when the read lands

        Assert.Equal("Agents at work", agents.Heading);
        Assert.EndsWith("waiting on you", agents.Entries[0].Detail, StringComparison.Ordinal);
        Assert.EndsWith("working", agents.Entries[1].Detail, StringComparison.Ordinal);
        Assert.Equal(2, agents.Entries.Count);
    }, Token);

    [Fact]
    public Task Words_of_a_title_find_an_agent_and_Enter_opens_its_sheet() => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard();
        await AgentsListed(shell);

        shell.Palette.Query = "private";
        await shell.Palette.Run(shell.Palette.Entries.Single(e => string.Equals(e.Label, "private title", StringComparison.Ordinal)), Token);

        Assert.Equal((PageId.Agents, "claude-code/aaaaaaaa-0000-4000-8000-000000000001", false), (shell.CurrentPage, shell.SheetSubject, shell.Palette.IsOpen));
    }, Token);

    [Fact]
    public Task An_agents_name_says_what_it_is_doing() => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard();

        await AgentsListed(shell);

        Assert.EndsWith(", waiting on you", shell.Palette.Sections[^1].Entries[0].Name, StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task Reopening_shows_no_agent_of_the_last_time_and_the_late_read_moves_nothing() => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard();
        await AgentsListed(shell);
        shell.Palette.Close();
        _server.SessionsGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        shell.Palette.Open();
        var before = (Agents: shell.Palette.Sections.Any(s => string.Equals(s.Heading, "Agents at work", StringComparison.Ordinal)), shell.Palette.Selected?.Id);
        _server.SessionsGate.SetResult();
        await AgentsListed(shell);

        Assert.False(before.Agents);
        Assert.Equal(before.Id, shell.Palette.Selected?.Id);
    }, Token);

    [Fact]
    public Task A_selection_moved_before_the_agents_arrive_stays_where_it_was() => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard();
        shell.Palette.Close();
        _server.SessionsGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shell.Palette.Open();
        shell.Palette.Move(3);
        var moved = shell.Palette.Selected?.Id;

        _server.SessionsGate.SetResult();
        await AgentsListed(shell);

        Assert.Equal((moved, true), (shell.Palette.Selected?.Id, shell.Palette.FollowsSelection));
    }, Token);

    [Fact]
    public Task A_failed_read_of_the_sessions_leaves_the_agents_out() => UiThread.Run(async () =>
    {
        _server.SessionAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-HTTP-503", "not ready");

        var shell = await ShellWithABoard();

        Assert.DoesNotContain(shell.Palette.Entries, e => e.Id.StartsWith("agent:", StringComparison.Ordinal));
    }, Token);

    [Fact]
    public Task The_same_number_in_another_repositorys_issue_link_is_not_this_card() => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard();

        shell.Palette.Query = "https://github.com/other/lib/issues/4469";
        var theirs = shell.Palette.Entries.Count;
        shell.Palette.Query = "https://github.com/acme/app/issues/4469";

        Assert.Equal(0, theirs);
        Assert.Equal(["#4469 Rate limit the export"], shell.Palette.Entries.Select(e => e.Label), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task Words_with_a_slash_find_their_card_by_title() => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard(BoardSamples.Card("crd_11", "In Progress", "Speed up CI/CD caching", issue: "GH-5"));

        shell.Palette.Query = "ci/cd";

        Assert.Contains("#5 Speed up CI/CD caching", shell.Palette.Entries.Select(e => e.Label), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task A_number_match_leads_a_title_that_only_holds_the_digits() => UiThread.Run(async () =>
    {
        var shell = await ShellWithABoard(
            BoardSamples.Card("crd_12", "Backlog", "Fix the 404 page", issue: "GH-12"),
            BoardSamples.Card("crd_13", "In Progress", "Retry the upload", issue: "GH-4041"));

        shell.Palette.Query = "404";

        Assert.Equal("#4041 Retry the upload", shell.Palette.Selected?.Label);
    }, Token);

    private static async Task AgentsListed(ShellViewModel shell)
    {
        for (var i = 0; i < 400 && !shell.Palette.Entries.Any(e => string.Equals(e.Label, "private title", StringComparison.Ordinal)); i++)
        {
            await Task.Delay(5, Token);
        }
    }
}
