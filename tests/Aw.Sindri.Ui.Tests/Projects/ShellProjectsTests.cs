using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>The Projects page in the shell: it reads only while it is the page shown.</summary>
[Lane(TestLane.Unit)]
public sealed class ShellProjectsTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Shell()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Until(() => shell.State == ShellState.Normal);
        return shell;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.True(condition());
    }

    [Fact]
    public Task Going_to_Projects_reads_the_list() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        shell.Projects.SetView(ViewModels.Projects.ProjectView.All);
        shell.GoTo(PageId.Projects);
        await Until(() => !shell.Projects.IsLoading);

        Assert.Equal((true, 1), (shell.IsProjects, _server.ProjectsCalls));
        Assert.Equal(3, shell.Projects.Groups.Sum(g => g.Count));   // one row per open project, whatever the grouping
    }, Token);

    [Fact]
    public Task The_footer_names_the_palette_key_that_the_search_field_shows() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        Assert.Equal(shell.Text.SearchKey, Assert.Single(shell.Projects.KeyHints, h => h.Word == "palette").Key);
    }, Token);

    [Fact]
    public Task The_page_reads_nothing_while_another_page_is_shown() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        await Task.Delay(50, Token);

        Assert.Equal(0, _server.ProjectsCalls);
        Assert.True(shell.Projects.IsLoading);
    }, Token);

    [Fact]
    public Task Connect_Linear_opens_the_Connections_page() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        shell.GoTo(PageId.Projects);

        shell.Projects.RequestConnect();

        Assert.Equal(PageId.Connections, shell.CurrentPage);
    }, Token);

    [Fact]
    public Task On_Projects_the_view_keys_pick_its_view() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        shell.GoTo(PageId.Projects);
        await Until(() => !shell.Projects.IsLoading);

        Assert.True(shell.Press("2"));

        Assert.Equal(ViewModels.Projects.ProjectView.MyWork, shell.Projects.View);
    }, Token);

    [Fact]
    public Task Off_Projects_a_view_key_leaves_its_view_alone() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        shell.GoTo(PageId.Home);

        _ = shell.Press("2");

        Assert.Equal(ViewModels.Projects.ProjectView.All, shell.Projects.View);
    }, Token);

    [Fact]
    public Task The_palettes_Add_project_opens_the_Add_project_sheet() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        shell.Palette.AddProject!.Invoke();

        Assert.True(shell.IsProjectAddSheet);
    }, Token);
}
