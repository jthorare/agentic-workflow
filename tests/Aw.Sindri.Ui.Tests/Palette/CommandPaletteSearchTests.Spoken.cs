using System.Net;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Palette;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Tests.Palette;

/// <summary>A screen reader learns of a row that is offered but not selected, and of what Enter does then (issue 6088).</summary>
public sealed partial class CommandPaletteSearchTests
{
    private const string IssueLink = "https://github.com/acme/app/issues/1234";

    private void HoldTheAgents(ShellViewModel shell)
    {
        shell.Palette.Close();
        _server.SessionsGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        shell.Palette.Open();
    }

    [Fact]
    public Task A_lone_row_that_is_not_selected_is_said_with_what_Enter_does() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        HoldTheAgents(shell);

        await Typed(shell, "#1234");

        var row = Assert.Single(shell.Palette.Entries);
        Assert.StartsWith(Labels.Palette + ". " + row.Name + ". " + Labels.PaletteEnterWaits, shell.Palette.Announcement, StringComparison.Ordinal);
        _server.SessionsGate!.SetResult();
    }, Token);

    [Fact]
    public Task A_row_the_arrows_choose_is_said_as_any_other() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        HoldTheAgents(shell);
        await Typed(shell, "#1234");

        shell.Palette.Move(1);

        Assert.Equal(Assert.Single(shell.Palette.Entries).Name + ", 1 of 1", shell.Palette.Announcement);
        _server.SessionsGate!.SetResult();
    }, Token);

    [Fact]
    public Task A_row_that_becomes_selected_is_said_without_the_line_about_Enter() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        HoldTheAgents(shell);
        await Typed(shell, "#1234");

        _server.SessionsGate!.SetResult();
        await Until(() => shell.Palette.Selected is not null);

        Assert.Equal(shell.Palette.Selected!.Name + ", 1 of 1", shell.Palette.Announcement);
    }, Token);

    [Fact]
    public Task An_arrival_is_said_once_with_the_chosen_row() => UiThread.Run(async () =>
    {
        _server.SearchFails = true;
        var shell = await Shell();
        HoldTheAgents(shell);
        await Typed(shell, "#1234");
        shell.Palette.Move(1);
        var said = new List<string>();
        shell.Palette.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CommandPaletteViewModel.Announcement))
            {
                said.Add(shell.Palette.Announcement);
            }
        };

        _server.SessionsGate!.SetResult();
        await Until(() => said.Count > 0);

        Assert.StartsWith(shell.Palette.Selected!.Name + ", 1 of 1", Assert.Single(said), StringComparison.Ordinal);
    }, Token);

    [Fact]
    public Task Under_found_rows_the_offer_is_said_as_not_selected() => UiThread.Run(async () =>
    {
        _server.Found["export"] = _retry;
        var shell = await Shell();

        await Typed(shell, "export");

        var another = shell.Palette.Entries[^1];
        Assert.Equal(shell.Palette.Selected!.Name + ", 1 of 4. " + another.Name + ". " + Labels.PaletteNotSelected, shell.Palette.Announcement);
    }, Token);

    [Fact]
    public Task The_line_about_Enter_is_said_once_for_an_answer_and_not_at_each_key() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        HoldTheAgents(shell);
        var said = 0;
        shell.Palette.PropertyChanged += (_, e) =>
            said += e.PropertyName is nameof(CommandPaletteViewModel.Announcement) && shell.Palette.Announcement.Contains(Labels.PaletteEnterWaits, StringComparison.Ordinal) ? 1 : 0;

        shell.Palette.Query = "#1";
        shell.Palette.Query = "#12";
        shell.Palette.Query = "#123";
        await Typed(shell, "#1234");

        Assert.Equal(1, said);
        _server.SessionsGate!.SetResult();
    }, Token);

    [Fact]
    public Task A_pasted_issue_link_is_selected_while_the_agents_are_read() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        HoldTheAgents(shell);

        await Typed(shell, IssueLink);

        Assert.Equal(AddIssue, shell.Palette.Selected?.Label);
        _server.SessionsGate!.SetResult();
    }, Token);

    [Fact]
    public Task A_pasted_issue_link_is_not_selected_when_the_search_failed() => UiThread.Run(async () =>
    {
        _server.SearchFails = true;
        var shell = await Shell();

        await Typed(shell, IssueLink);

        Assert.Equal(AddIssue, Assert.Single(shell.Palette.Entries).Label);
        Assert.Null(shell.Palette.Selected);
    }, Token);

    [Fact]
    public Task A_pasted_issue_link_is_not_selected_when_the_agents_could_not_be_read() => UiThread.Run(async () =>
    {
        _server.SessionAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-HTTP-503", "not ready");
        var shell = await Shell();

        await Typed(shell, IssueLink);

        Assert.Equal(AddIssue, Assert.Single(shell.Palette.Entries).Label);
        Assert.Null(shell.Palette.Selected);
    }, Token);
}
