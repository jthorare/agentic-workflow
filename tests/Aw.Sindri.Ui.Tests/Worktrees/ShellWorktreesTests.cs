using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Worktrees;

/// <summary>The Worktrees page in the shell: the palette and System's link open it, it is not a tab, it reads only while it is the page shown, and Open in Rex goes to Agents.</summary>
[Lane(TestLane.Unit)]
public sealed class ShellWorktreesTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Shell()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(_store), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        for (var i = 0; i < 400 && shell.State != ShellState.Normal; i++)
        {
            await Task.Delay(5, Token);
        }

        return shell;
    }

    [Fact]
    public Task Going_to_Worktrees_shows_the_page_which_is_not_a_tab_and_then_reads() => UiThread.Run(async () =>
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "boards/ui"));
        var shell = await Shell();
        Assert.Empty(_server.WorktreeCallLog);   // not shown yet: nothing was read

        shell.GoTo(PageId.Worktrees);
        await shell.WorktreesPage.CatchUp;

        Assert.Equal((PageId.Worktrees, true, "Worktrees"), (shell.CurrentPage, shell.IsWorktrees, shell.PageName));
        Assert.DoesNotContain(shell.Navigation, n => n.Page == PageId.Worktrees);
        Assert.Contains(PageId.Worktrees, shell.Pages);
        _ = Assert.Single(shell.WorktreesPage.Rows);
    }, Token);

    [Fact]
    public Task The_palette_lists_Worktrees() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        shell.Palette.Open();
        var entries = shell.Palette.Sections.Single(s => string.Equals(s.Heading, Labels.PaletteGoTo, StringComparison.Ordinal)).Entries;

        Assert.Contains(entries, e => string.Equals(e.Label, "Worktrees", StringComparison.Ordinal) && !e.HasKey);
    }, Token);

    [Fact]
    public Task Running_the_palette_entry_goes_to_Worktrees() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        shell.Palette.Open();

        await shell.Palette.Run(shell.Palette.Entries.First(static e => string.Equals(e.Id, "go:Worktrees", StringComparison.Ordinal)), Token);

        Assert.Equal(PageId.Worktrees, shell.CurrentPage);
    }, Token);

    [Fact]
    public Task Open_in_Rex_on_a_bound_worktree_goes_to_the_Agents_page() => UiThread.Run(async () =>
    {
        _server.SeedWorktrees(Wt.Tracked("wt_a", "boards/ui") with { Session = "claude-code/s1" });
        var shell = await Shell();
        shell.GoTo(PageId.Worktrees);
        await shell.WorktreesPage.CatchUp;

        Assert.Single(shell.WorktreesPage.Rows).OpenInRex();

        Assert.Equal(PageId.Agents, shell.CurrentPage);
    }, Token);
}
