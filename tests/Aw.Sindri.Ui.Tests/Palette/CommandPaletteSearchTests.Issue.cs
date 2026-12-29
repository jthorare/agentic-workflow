using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Board;

namespace Aw.Sindri.Ui.Tests.Palette;

/// <summary>An issue of the board's repository that no card holds is added by its number or link (issue 6088).</summary>
public sealed partial class CommandPaletteSearchTests
{
    private const string AddIssue = "Add a card for acme/app#1234";

    [Theory]
    [InlineData("#1234")]
    [InlineData("acme/app#1234")]
    [InlineData("Acme/App#1234")]
    [InlineData("https://github.com/acme/app/issues/1234")]
    [InlineData("https://github.com/Acme/App/issues/1234#issuecomment-1")]
    public Task An_issue_with_no_card_has_one_row_that_adds_it_and_only_on_Enter(string query) => UiThread.Run(async () =>
    {
        var shell = await Shell();

        await Typed(shell, query);
        var row = Assert.Single(shell.Palette.Entries);
        var before = _server.AddedCards.Count;

        Assert.Equal((AddIssue, "On the board " + shell.Board.BoardName, 0), (row.Label, row.Detail, before));
        Assert.Same(row, shell.Palette.Selected);

        await shell.Palette.Run(row, Token);
        await Until(() => _server.AddedCards.Count == 1);

        Assert.Equal("https://github.com/acme/app/issues/1234", _server.AddedCards[0].Title);
        Assert.False(shell.Palette.IsOpen);
    }, Token);

    [Fact]
    public Task An_issue_named_with_its_repository_finds_the_card_that_holds_it() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        await Typed(shell, "acme/app#4469");

        Assert.Equal(["#4469 Rate limit the export"], Shown(shell), StringComparer.Ordinal);
    }, Token);

    [Fact]
    public Task A_card_with_a_longer_number_stays_first_and_the_issue_row_is_under_it() => UiThread.Run(async () =>
    {
        var shell = await Shell(BoardSamples.Card("crd_10", "In Progress", "Add a dry run", issue: "GH-12345"));

        await Typed(shell, "#1234");

        Assert.Equal(["#12345 Add a dry run", AddIssue], Shown(shell), StringComparer.Ordinal);
        Assert.Equal("card:crd_10", shell.Palette.Selected?.Id);
    }, Token);

    [Fact]
    public Task A_number_that_is_a_found_pull_request_is_not_offered_as_an_issue() => UiThread.Run(async () =>
    {
        _server.Found["#12"] = _retry with { Issues = [] };
        var shell = await Shell();

        await Typed(shell, "#12");

        Assert.Equal(["#12 Retry the upload"], Shown(shell), StringComparer.Ordinal);
    }, Token);

    [Theory]
    [InlineData("https://github.com/other/app/issues/1234")]
    [InlineData("other/app#1234")]
    public Task An_issue_of_another_repository_is_not_offered(string query) => UiThread.Run(async () =>
    {
        var shell = await Shell();

        await Typed(shell, query);

        Assert.Empty(shell.Palette.Entries);
    }, Token);

    [Fact]
    public Task The_issue_row_is_not_selected_while_the_agents_are_read() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        shell.Palette.Close();
        _server.SessionsGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shell.Palette.Open();

        await Typed(shell, "#1234");

        Assert.Equal(AddIssue, Assert.Single(shell.Palette.Entries).Label);
        Assert.Null(shell.Palette.Selected);

        _server.SessionsGate.SetResult();
        await Until(() => shell.Palette.Selected is not null);
    }, Token);

    [Fact]
    public Task The_issue_row_is_not_selected_when_the_search_failed() => UiThread.Run(async () =>
    {
        _server.SearchFails = true;
        var shell = await Shell();

        await Typed(shell, "#1234");

        Assert.Equal(AddIssue, Assert.Single(shell.Palette.Entries).Label);
        Assert.Null(shell.Palette.Selected);
    }, Token);

    [Fact]
    public Task No_issue_row_shows_before_the_search_has_answered() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        _server.SearchGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await Typed(shell, "#1234");

        Assert.Empty(shell.Palette.Entries);
        _server.SearchGate.SetResult();
    }, Token);
}
