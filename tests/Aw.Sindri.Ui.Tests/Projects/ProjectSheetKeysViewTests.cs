using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Projects;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Projects;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Projects;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>The project sheet's keyboard shortcuts in a headless window (#2967): Ctrl/Cmd+S, Enter in a single-line field, sheet-level keys, and Esc discard focus.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ProjectSheetKeysViewTests : FrameHost
{
    private static readonly RawInputModifiers _command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    private static async Task Shown(Action<ProjectSheetFixture>? configure, Func<Window, ProjectSheetFixture, ProjectSheetViewModel, Task> body)
    {
        var fixture = new ProjectSheetFixture();
        configure?.Invoke(fixture);
        var sheet = await fixture.Opened(ProjectSheetFixture.Attached, Token);
        var window = new Window { Width = 520, Height = 900, Content = new ProjectSheetView { DataContext = sheet } };
        window.Show();
        try
        {
            Settle(window);
            await body(window, fixture, sheet);
        }
        finally
        {
            window.Close();
        }
    }

    private async Task<(ShellWindow Window, ShellViewModel Shell)> OpenAttachedInShell()
    {
        var (window, shell) = await Connected();
        shell.Navigate(new DeepLink(DeepLinkKind.Project, ProjectSheetFixture.Attached));
        await Until(window, () => shell.ProjectSheet.IsShown && Visible(window, "ProjectEdit"), "the project sheet never opened");
        return (window, shell);
    }

    [Fact]
    public Task Ctrl_S_saves_the_project_edit_form() => OnUi(() => Shown(configure: null, async (window, fixture, sheet) =>
    {
        sheet.BeginEdit();
        await Until(window, () => Visible(window, "ProjectEditTarget"), "the edit form never showed");
        var target = Named<TextBox>(window, "ProjectEditTarget");
        sheet.EditTarget = "2026-02-01";
        _ = target.Focus();
        await Until(window, () => target.IsFocused, "the target box never took focus");

        window.KeyPressQwerty(PhysicalKey.S, _command);
        await Until(window, () => fixture.Server.ProjectWrites.Count == 1 && !sheet.IsEditing, "Ctrl+S never saved the form");

        Assert.Equal("2026-02-01", Assert.IsType<ProjectChange>(fixture.Server.ProjectWrites[0].Body).Target);
    }));

    [Fact]
    public Task Enter_in_a_single_line_field_submits_and_in_multiline_links_keeps_editing() => OnUi(() => Shown(
        f => f.Serve(ProjectSheetFixture.Attached, c => c["origin"] = "handMade"),
        async (window, fixture, sheet) =>
        {
            sheet.BeginEdit();
            await Until(window, () => Visible(window, "ProjectEditLinks"), "the edit form never showed");
            var links = Named<TextBox>(window, "ProjectEditLinks");
            _ = links.Focus();
            await Until(window, () => links.IsFocused, "the links box never took focus");

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Settle(window);
            Assert.True(sheet.IsEditing);
            Assert.Empty(fixture.Server.ProjectWrites);

            var name = Named<TextBox>(window, "ProjectEditName");
            sheet.EditName = "Kitchen redo";
            _ = name.Focus();
            await Until(window, () => name.IsFocused, "the name box never took focus");

            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            await Until(window, () => fixture.Server.ProjectWrites.Count == 1 && !sheet.IsEditing, "Enter never submitted the name field");

            Assert.Equal("Kitchen redo", Assert.IsType<ProjectChange>(fixture.Server.ProjectWrites[0].Body).Name);
        }));

    [Fact]
    public Task Sheet_keys_run_from_a_button_and_are_ignored_in_a_text_box() => OnUi(async () =>
    {
        var (window, shell) = await OpenAttachedInShell();
        var sheet = shell.ProjectSheet;
        var edit = Named<Button>(window, "ProjectEdit");
        _ = edit.Focus();
        await Until(window, () => edit.IsFocused, "the Edit button never took focus");

        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.None);
        await Until(window, () => Named<ItemsControl>(window, "ProjectStateChips").GetVisualDescendants().OfType<Button>().Any(static b => b.IsFocused), "S never focused the state chips");

        _ = edit.Focus();
        await Until(window, () => edit.IsFocused, "the Edit button never took focus again");
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, keySymbol: null);
        await Until(window, () => sheet.IsConfirmingRemove && Named<Button>(window, "ProjectKeep").IsFocused, "Delete never asked to remove");
        sheet.Keep();

        sheet.BeginEdit();
        await Until(window, () => Visible(window, "ProjectEditTarget"), "the edit form never showed");
        var target = Named<TextBox>(window, "ProjectEditTarget");
        _ = target.Focus();
        await Until(window, () => target.IsFocused, "the target box never took focus");

        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, keySymbol: null);
        Settle(window);
        Assert.False(sheet.IsConfirmingRemove);
    });

    [Fact]
    public Task G_then_H_with_focus_in_the_sheet_goes_Home_and_hides_nothing() => OnUi(async () =>
    {
        var led = new ProjectSheetFixture();
        led.Serve(ProjectSheetFixture.Led, static c => (c["origin"], c["name"], c["version"]) = ("led", "Checkout rewrite", 0));
        Server.ProjectAnswers[ProjectSheetFixture.Led] = led.Server.ProjectAnswers[ProjectSheetFixture.Led];
        var (window, shell) = await Connected();
        shell.GoTo(PageId.Projects);
        shell.Navigate(new DeepLink(DeepLinkKind.Project, Uri.EscapeDataString(ProjectSheetFixture.Led)));
        await Until(window, () => shell.ProjectSheet.IsShown && Visible(window, "ProjectHide"), "the project sheet never opened");
        var hide = Named<Button>(window, "ProjectHide");
        _ = hide.Focus();
        await Until(window, () => hide.IsFocused, "the Hide button never took focus");

        window.KeyPressQwerty(PhysicalKey.G, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.H, RawInputModifiers.None);
        Settle(window);

        Assert.Equal(PageId.Home, shell.CurrentPage);
        Assert.Empty(Server.ProjectWrites);
    });

    [Fact]
    public Task Esc_with_unsaved_edits_asks_Discard_changes_with_focus_on_Keep_editing_and_Discard_closes_the_sheet() => OnUi(async () =>
    {
        var (window, shell) = await OpenAttachedInShell();
        shell.ProjectSheet.BeginEdit();
        await Until(window, () => Visible(window, "ProjectEditTarget"), "the edit form never showed");
        shell.ProjectSheet.EditTarget = "2026-02-01";
        var target = Named<TextBox>(window, "ProjectEditTarget");
        _ = target.Focus();
        await Until(window, () => target.IsFocused, "the target box never took focus");

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await Until(window, () => Visible(window, "ProjectDiscardAsk") && Named<Button>(window, "ProjectKeepEditing").IsFocused, "Esc never focused Keep editing");
        Assert.True(shell.IsSheetOpen);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await Until(window, () => !shell.ProjectSheet.IsConfirmingDiscard && target.IsFocused, "second Esc never returned focus to the form");

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        await Until(window, () => shell.ProjectSheet.IsConfirmingDiscard, "Esc never asked again");
        shell.ProjectSheet.Discard();
        await Until(window, () => !shell.IsSheetOpen, "Discard never closed the sheet");
    });
}
