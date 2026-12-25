using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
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

    private readonly ProjectsShellFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static PaletteEntry Entry(ShellViewModel shell, string label) =>
        shell.Palette.Entries.Single(e => string.Equals(e.Label, label, StringComparison.Ordinal));

    [Fact]
    public Task C_on_Projects_reopens_Add_project_after_close_and_never_opens_Create_item() => UiThread.Run(async () =>
    {
        var shell = await _f.OnProjects(Token);

        Assert.True(shell.Press("C"));
        Assert.Equal((true, true, false), (shell.IsSheetOpen, shell.IsProjectAddSheet, shell.Create.IsOpen));

        // Pressing C again while Add project is open does not fall through to Create item.
        Assert.True(shell.Press("C"));
        Assert.False(shell.Create.IsOpen);

        // Closing Add project keeps SheetLink; C on Projects must still reopen Add project, not Create item.
        shell.CloseSheet();
        Assert.True(shell.Press("C"));
        Assert.Equal((true, true, false), (shell.IsSheetOpen, shell.IsProjectAddSheet, shell.Create.IsOpen));

        shell.CloseSheet();
        shell.GoTo(PageId.Home);
        Assert.True(shell.Press("C"));
        Assert.True(shell.Create.IsOpen);
    }, Token);

    [Fact]
    public Task Palette_from_Home_loads_all_non_hidden_projects_without_adding_a_fifth_section() => UiThread.Run(async () =>
    {
        var shell = await _f.Shell(Token);

        shell.Palette.Open();

        Assert.Equal(["Actions", "Go to", "Settings", "Sindri"], shell.Palette.Sections.Select(s => s.Heading), StringComparer.Ordinal);
        Assert.Contains(shell.Palette.Entries, e => string.Equals(e.Label, "Open project Checkout rewrite", StringComparison.Ordinal));
        Assert.Contains(shell.Palette.Entries, e => string.Equals(e.Label, "Open project Kitchen", StringComparison.Ordinal));
        Assert.Contains(shell.Palette.Entries, e => string.Equals(e.Label, "Open project Mobile app", StringComparison.Ordinal));
        Assert.Contains(shell.Palette.Entries, e => string.Equals(e.Label, "Open project Search relaunch", StringComparison.Ordinal));
        Assert.DoesNotContain(shell.Palette.Entries, e => string.Equals(e.Label, "Open project Billing cleanup", StringComparison.Ordinal));

        await shell.Palette.Run(Entry(shell, "Open project Mobile app"), Token);
        await ProjectsShellFixture.Until(() => shell.ProjectSheet.IsShown, Token);

        Assert.Equal((false, true, true, Mobile), (shell.Palette.IsOpen, shell.IsSheetOpen, shell.IsProjectSheet, shell.ProjectSheet.Id));
    }, Token);

    [Fact]
    public Task Palette_actions_for_open_sheet_navigate_close_sheet_announce_and_preserve_unsaved_notes() => UiThread.Run(async () =>
    {
        var shell = await _f.OnProjects(Token);
        shell.Navigate(new DeepLink(DeepLinkKind.Project, Mobile));
        await ProjectsShellFixture.Until(() => shell.ProjectSheet.IsShown, Token);

        shell.Palette.Open();
        await shell.Palette.Run(Entry(shell, "Set state: Mobile app"), Token);
        Assert.Equal((false, false, true, true), (shell.Palette.IsOpen, shell.IsSheetOpen, shell.Projects.RowAction.IsOpen, shell.Projects.RowAction.IsStatePicker));
        Assert.Equal("State for Mobile app", shell.NeedsYouAnnouncement);

        shell.GoTo(PageId.Home);
        Assert.False(shell.Projects.RowAction.IsOpen);
        shell.GoTo(PageId.Projects);
        await ProjectsShellFixture.Until(() => !shell.Projects.IsLoading, Token);
        Assert.True(shell.Projects.Select(Mobile));

        shell.Palette.Open();
        await shell.Palette.Run(Entry(shell, "Open in Linear: Mobile app"), Token);
        Assert.Equal(["https://linear.app/acme/project/5"], _f.Launcher.Opened, StringComparer.Ordinal);

        shell.Palette.Open();
        await shell.Palette.Run(Entry(shell, "Edit notes: Mobile app"), Token);
        await ProjectsShellFixture.Until(() => shell.ProjectSheet.IsShown && shell.ProjectSheet.NotesCard?.IsEditing == true, Token);
        shell.ProjectSheet.NotesCard!.Draft = "unsaved draft";   // why: verified non-null by Until above
        shell.ProjectSheet.EditNotesPressed();
        Assert.Equal("unsaved draft", shell.ProjectSheet.NotesCard.Draft);

        shell.ProjectSheet.NotesCard.CancelEdit();
        shell.CloseSheet();
        shell.Palette.Open();
        await shell.Palette.Run(Entry(shell, "Remove: Mobile app"), Token);
        await ProjectsShellFixture.Until(() => shell.ProjectSheet.IsConfirmingRemove, Token);
    }, Token);

    [Fact]
    public Task Hidden_project_sheet_off_All_offers_Unhide_and_row_hide_closes_open_project_sheet() => UiThread.Run(async () =>
    {
        var shell = await _f.OnProjects(Token);
        var hiddenOne = JsonNode.Parse(GoldenFiles.Api("projects-id", "attached"))!.AsObject();
        hiddenOne["hidden"] = true;
        hiddenOne["project"]!["id"] = HiddenLed;
        hiddenOne["project"]!["origin"] = "led";
        hiddenOne["project"]!["name"] = "Billing cleanup";
        _f.Server.ProjectAnswers[HiddenLed] = new RouteAnswer(HttpStatusCode.OK, hiddenOne.ToJsonString());

        shell.Projects.SetView(ProjectView.MyWork);
        shell.Navigate(new DeepLink(DeepLinkKind.Project, Uri.EscapeDataString(HiddenLed)));
        await ProjectsShellFixture.Until(() => shell.ProjectSheet.IsShown, Token);

        shell.Palette.Open();
        Assert.Contains(shell.Palette.Entries, e => string.Equals(e.Label, "Unhide: Billing cleanup", StringComparison.Ordinal));
        Assert.DoesNotContain(shell.Palette.Entries, e => string.Equals(e.Label, "Hide: Billing cleanup", StringComparison.Ordinal));
        Assert.DoesNotContain(shell.Palette.Entries, e => string.Equals(e.Label, "Edit notes: Billing cleanup", StringComparison.Ordinal));
        shell.Palette.Close();

        // Hiding a led project via RowAction closes its open ProjectSheet cleanly.
        var ledOne = JsonNode.Parse(GoldenFiles.Api("projects-id", "attached"))!.AsObject();
        ledOne["project"]!["id"] = Checkout;
        ledOne["project"]!["origin"] = "led";
        ledOne["project"]!["name"] = "Checkout rewrite";
        _f.Server.ProjectAnswers[Checkout] = new RouteAnswer(HttpStatusCode.OK, ledOne.ToJsonString());
        shell.Projects.SetView(ProjectView.All);
        shell.Navigate(new DeepLink(DeepLinkKind.Project, Uri.EscapeDataString(Checkout)));
        await ProjectsShellFixture.Until(() => shell.ProjectSheet.IsShown, Token);
        Assert.True(shell.Projects.Select(Checkout));
        Assert.True(shell.Projects.Press("H"));
        await shell.Projects.RowAction.Confirm(Token);
        Assert.False(shell.IsSheetOpen);
    }, Token);

    [Fact]
    public Task Closing_sheet_while_loading_clears_pending_row_action() => UiThread.Run(async () =>
    {
        var shell = await _f.OnProjects(Token);
        _f.Server.ProjectAnswers[Mobile] = RouteAnswer.Problem(HttpStatusCode.NotFound, "SND-PROJECT-404", "gone");
        Assert.True(shell.Projects.Select(Mobile));

        Assert.True(shell.Projects.Press("Delete"));
        shell.CloseSheet();
        _ = _f.Server.ProjectAnswers.Remove(Mobile);
        shell.Navigate(new DeepLink(DeepLinkKind.Project, Mobile));
        await ProjectsShellFixture.Until(() => shell.ProjectSheet.IsShown, Token);

        Assert.False(shell.ProjectSheet.IsConfirmingRemove);
    }, Token);

    [Fact]
    public void Shortcuts_sheet_lists_Projects_keys_and_initializes_without_static_order_bug()
    {
        var catalog = new CatalogViewModel(new FakeClipboard(), new FakeTimeProvider(A.Noon));
        var sheet = new ShortcutsViewModel(catalog);

        sheet.Open();

        List<(string Keys, string Action)> rows = [.. sheet.Rows.Select(r => (r.Keys, r.Action))];
        Assert.Contains(rows, r => r.Action.Contains("Projects", StringComparison.Ordinal) && r.Keys.Contains('1', StringComparison.Ordinal));
        Assert.Contains(rows, r => r.Action.Contains("add project", StringComparison.OrdinalIgnoreCase) && string.Equals(r.Keys, "C", StringComparison.Ordinal));
        Assert.Contains(rows, r => r.Action.Contains("On a project row: set state", StringComparison.Ordinal) && string.Equals(r.Keys, "S", StringComparison.Ordinal));
        Assert.Contains(rows, r => r.Action.Contains("On a project row: hide or unhide", StringComparison.Ordinal) && string.Equals(r.Keys, "H", StringComparison.Ordinal));
        Assert.Contains(rows, r => r.Action.Contains("On a project row: edit notes", StringComparison.Ordinal) && string.Equals(r.Keys, "E", StringComparison.Ordinal));
        Assert.Contains(rows, r => r.Action.Contains("On a project row: remove", StringComparison.Ordinal) && r.Keys.Contains("Delete", StringComparison.Ordinal));
    }
}
