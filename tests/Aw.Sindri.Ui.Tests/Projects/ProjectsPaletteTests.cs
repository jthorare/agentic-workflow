using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Controls;
using Aw.Sindri.Ui.ViewModels.Palette;
using Aw.Sindri.Ui.ViewModels.Projects;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>Projects in the command palette, C on Projects opening Add project, and the ? sheet listing Projects keys (#2964).</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectsPaletteTests
{
    private const string Checkout = "linear:project/00000000-0000-4000-8000-000000000001";
    private const string Mobile = "prj_00000000000000000000000008";
    private const string HiddenLed = "linear:project/00000000-0000-4000-8000-000000000002";

    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };
    private readonly FakeLauncher _launcher = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Shell()
    {
        _records.Write(A.Record());
        var window = WindowPorts.None with { Launcher = _launcher };
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard(), motion: null, window);
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await Until(() => shell.State == ShellState.Normal);
        return shell;
    }

    private async Task<ShellViewModel> OnProjects()
    {
        var shell = await Shell();
        shell.Projects.SetView(ProjectView.All);
        shell.GoTo(PageId.Projects);
        await Until(() => !shell.Projects.IsLoading);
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

    private static PaletteEntry Entry(ShellViewModel shell, string label) =>
        shell.Palette.Entries.Single(e => string.Equals(e.Label, label, StringComparison.Ordinal));

    [Fact]
    public Task C_on_Projects_opens_Add_project_sheet_and_off_Projects_opens_Create_item() => UiThread.Run(async () =>
    {
        var shell = await OnProjects();

        Assert.True(shell.Press("C"));
        Assert.Equal((true, true, false), (shell.IsSheetOpen, shell.IsProjectAddSheet, shell.Create.IsOpen));

        shell.CloseSheet();
        shell.GoTo(PageId.Home);
        Assert.True(shell.Press("C"));
        Assert.True(shell.Create.IsOpen);
    }, Token);

    [Fact]
    public Task Palette_lists_Open_project_for_each_visible_project_and_running_one_opens_its_sheet() => UiThread.Run(async () =>
    {
        var shell = await OnProjects();

        shell.Palette.Open();

        Assert.Contains(shell.Palette.Entries, e => string.Equals(e.Label, "Open project Checkout rewrite", StringComparison.Ordinal));
        Assert.Contains(shell.Palette.Entries, e => string.Equals(e.Label, "Open project Kitchen", StringComparison.Ordinal));
        Assert.Contains(shell.Palette.Entries, e => string.Equals(e.Label, "Open project Mobile app", StringComparison.Ordinal));

        await shell.Palette.Run(Entry(shell, "Open project Mobile app"), Token);
        await Until(() => shell.ProjectSheet.IsShown);

        Assert.Equal((false, true, true, Mobile), (shell.Palette.IsOpen, shell.IsSheetOpen, shell.IsProjectSheet, shell.ProjectSheet.Id));
    }, Token);

    [Fact]
    public Task Palette_lists_actions_for_focused_attached_project_and_each_runs() => UiThread.Run(async () =>
    {
        var shell = await OnProjects();
        Assert.True(shell.Projects.Select(Mobile));

        shell.Palette.Open();
        await shell.Palette.Run(Entry(shell, "Set state: Mobile app"), Token);
        Assert.Equal((false, true, true), (shell.Palette.IsOpen, shell.Projects.RowAction.IsOpen, shell.Projects.RowAction.IsStatePicker));
        _ = shell.Projects.EscapeAction();

        shell.Palette.Open();
        await shell.Palette.Run(Entry(shell, "Open in Linear: Mobile app"), Token);
        Assert.Equal(["https://linear.app/acme/project/5"], _launcher.Opened, StringComparer.Ordinal);

        shell.Palette.Open();
        await shell.Palette.Run(Entry(shell, "Edit notes: Mobile app"), Token);
        await Until(() => shell.ProjectSheet.IsShown && shell.ProjectSheet.NotesCard?.IsEditing == true);

        shell.ProjectSheet.NotesCard?.CancelEdit();
        shell.CloseSheet();
        shell.Palette.Open();
        await shell.Palette.Run(Entry(shell, "Remove: Mobile app"), Token);
        await Until(() => shell.ProjectSheet.IsConfirmingRemove);
    }, Token);

    [Fact]
    public Task Palette_lists_Hide_for_led_and_Unhide_for_hidden_project_and_opens_confirm() => UiThread.Run(async () =>
    {
        var shell = await OnProjects();
        Assert.True(shell.Projects.Select(Checkout));

        shell.Palette.Open();
        Assert.DoesNotContain(shell.Palette.Entries, e => string.Equals(e.Label, "Set state: Checkout rewrite", StringComparison.Ordinal));
        Assert.DoesNotContain(shell.Palette.Entries, e => string.Equals(e.Label, "Remove: Checkout rewrite", StringComparison.Ordinal));
        await shell.Palette.Run(Entry(shell, "Hide: Checkout rewrite"), Token);
        Assert.Equal((true, true, "Hide Checkout rewrite?"), (shell.Projects.RowAction.IsOpen, shell.Projects.RowAction.IsConfirmingHide, shell.Projects.RowAction.Heading));
        _ = shell.Projects.EscapeAction();

        shell.Projects.Hidden.Toggle();
        Assert.True(shell.Projects.Select(HiddenLed));
        shell.Palette.Open();
        await shell.Palette.Run(Entry(shell, "Unhide: Billing cleanup"), Token);
        Assert.Equal((true, true, "Unhide Billing cleanup?"), (shell.Projects.RowAction.IsOpen, shell.Projects.RowAction.IsConfirmingHide, shell.Projects.RowAction.Heading));
    }, Token);

    [Fact]
    public Task Palette_lists_actions_for_open_project_sheet_without_row_selection() => UiThread.Run(async () =>
    {
        var shell = await OnProjects();
        shell.Navigate(new DeepLink(DeepLinkKind.Project, Mobile));
        await Until(() => shell.ProjectSheet.IsShown);

        shell.Palette.Open();

        Assert.Contains(shell.Palette.Entries, e => string.Equals(e.Label, "Set state: Mobile app", StringComparison.Ordinal));
        Assert.Contains(shell.Palette.Entries, e => string.Equals(e.Label, "Edit notes: Mobile app", StringComparison.Ordinal));
        Assert.Contains(shell.Palette.Entries, e => string.Equals(e.Label, "Remove: Mobile app", StringComparison.Ordinal));
    }, Token);

    [Fact]
    public void Shortcuts_sheet_lists_Projects_keys()
    {
        var catalog = new CatalogViewModel(new FakeClipboard(), new FakeTimeProvider(A.Noon));
        var sheet = new ShortcutsViewModel(catalog);

        sheet.Open();

        var rows = sheet.Rows.Select(r => (r.Keys, r.Action)).ToList();
        Assert.Contains(rows, r => r.Action.Contains("Projects", StringComparison.Ordinal) && r.Keys.Contains("1", StringComparison.Ordinal));
        Assert.Contains(rows, r => r.Action.Contains("add project", StringComparison.OrdinalIgnoreCase) && string.Equals(r.Keys, "C", StringComparison.Ordinal));
        Assert.Contains(rows, r => r.Action.Contains("state", StringComparison.OrdinalIgnoreCase) && string.Equals(r.Keys, "S", StringComparison.Ordinal));
        Assert.Contains(rows, r => r.Action.Contains("hide", StringComparison.OrdinalIgnoreCase) && string.Equals(r.Keys, "H", StringComparison.Ordinal));
        Assert.Contains(rows, r => r.Action.Contains("notes", StringComparison.OrdinalIgnoreCase) && string.Equals(r.Keys, "E", StringComparison.Ordinal));
        Assert.Contains(rows, r => r.Action.Contains("remove", StringComparison.OrdinalIgnoreCase) && r.Keys.Contains("Delete", StringComparison.Ordinal));
    }
}
