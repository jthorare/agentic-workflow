using System.Net;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Projects;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Home.Tests.Views;

/// <summary>The Add project sheet in the window (projects page spec §3.2): the buttons that open it, its By hand form, and Esc.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ProjectAddViewTests : FrameHost
{
    private static readonly string[] _formControls = ["ProjectAddName", "ProjectAddState", "ProjectAddLinks", "ProjectAddNotes", "ProjectAddTarget", "ProjectAddSave", "ProjectAddCancel"];

    private async Task<(ShellWindow Window, ShellViewModel Shell)> OnProjects(string? scenario = null)
    {
        if (scenario is not null)
        {
            Server.ProjectsAnswer = RouteAnswer.Api("projects", scenario);
        }

        var (window, shell) = await Connected();
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading, "the Projects page never read the list");
        return (window, shell);
    }

    // The sheet opens on From Linear; the By hand tests switch to the form.
    private static async Task OpenByHand(ShellWindow window)
    {
        Click(window, "ProjectsAdd");
        await Until(window, () => Visible(window, "ProjectAddLinear"), "the Add project sheet never showed");
        Click(window, "ProjectAddTabHand");
        await Until(window, () => Visible(window, "ProjectAddForm"), "the Add project form never showed");
    }

    private static void Click(Window window, string name) =>
        Named<Button>(window, name).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public Task The_head_button_opens_the_sheet_on_From_Linear_and_By_hand_shows_the_form() => OnUi(async () =>
    {
        var (window, shell) = await OnProjects();

        Click(window, "ProjectsAdd");
        await Until(window, () => Visible(window, "ProjectAddLinear"), "the From Linear tab never showed");
        Assert.False(Visible(window, "ProjectAddForm"));
        Click(window, "ProjectAddTabHand");
        await Until(window, () => Visible(window, "ProjectAddForm"), "the Add project form never showed");

        Assert.Equal((true, "Add project"), (shell.IsProjectAddSheet, Named<TextBlock>(window, "SheetSubjectText").Text));
        Assert.All(_formControls, name => Assert.True(Visible(window, name), name));
        Assert.False(Named<Button>(window, "ProjectAddSave").IsEnabled);
    });

    [Fact]
    public Task In_the_empty_state_the_header_Add_project_opens_the_sheet() => OnUi(async () =>
    {
        var (window, shell) = await OnProjects("empty-leads-nothing");

        Click(window, "ProjectsAdd");

        await Until(window, () => shell.IsProjectAddSheet, "the sheet never opened");
    });

    [Fact]
    public Task Typing_a_name_enables_Save_and_Save_sends_it() => OnUi(async () =>
    {
        var (window, shell) = await OnProjects();
        await OpenByHand(window);

        Named<TextBox>(window, "ProjectAddName").Text = "Kitchen";
        Assert.True(Named<Button>(window, "ProjectAddSave").IsEnabled);
        Click(window, "ProjectAddSave");

        await Until(window, () => !shell.IsSheetOpen, "the sheet never closed after Save");
        Assert.Equal("Kitchen", Assert.IsType<ProjectAttach>(Assert.Single(Server.ProjectWrites).Body).Name);
    });

    [Fact]
    public Task The_tabs_switch_between_the_Linear_list_and_the_form() => OnUi(async () =>
    {
        var (window, _) = await OnProjects();
        await OpenByHand(window);

        Click(window, "ProjectAddTabLinear");
        Assert.Equal((false, true), (Visible(window, "ProjectAddForm"), Visible(window, "ProjectAddLinear")));
        Click(window, "ProjectAddTabHand");
        Assert.Equal((true, false), (Visible(window, "ProjectAddForm"), Visible(window, "ProjectAddLinear")));
    });

    [Fact]
    public Task Esc_closes_the_sheet_and_focus_returns_to_Add_project() => OnUi(async () =>
    {
        var (window, shell) = await OnProjects();
        await OpenByHand(window);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle(window);

        Assert.False(shell.IsSheetOpen);
        await Until(window, () => Named<Button>(window, "ProjectsAdd").IsFocused, "focus never went back to Add project");
    });

    [Fact]
    public Task The_Linear_tab_lists_the_rows_and_Attach_adds_the_project() => OnUi(async () =>
    {
        var (window, shell) = await OnProjects();
        Click(window, "ProjectsAdd");

        await Until(window, () => shell.ProjectAdd.LinearRows.Count == 3, "the Linear rows never showed");
        Assert.True(Visible(window, "ProjectAddSearch"));
        Assert.True(Visible(window, "ProjectAddLinearFootnote"));
        var attach = window.GetVisualDescendants().OfType<Button>().First(b => string.Equals(b.GetValue(AutomationProperties.NameProperty), "Attach api cleanup", StringComparison.Ordinal));
        attach.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));

        await Until(window, () => !shell.IsSheetOpen, "the sheet never closed after Attach");
        Assert.Equal("linear:project/00000000-0000-4000-8000-0000000000a3", Assert.IsType<ProjectAttach>(Assert.Single(Server.ProjectWrites).Body).Linear);
    });

    [Fact]
    public Task A_refusal_shows_under_the_button() => OnUi(async () =>
    {
        var (window, _) = await OnProjects();
        Server.ProjectWriteAnswer = RouteAnswer.Problem(HttpStatusCode.BadRequest, "SND-PROJECT-004", "name: too long");
        await OpenByHand(window);
        Named<TextBox>(window, "ProjectAddName").Text = "Kitchen";

        Click(window, "ProjectAddSave");

        await Until(window, () => Visible(window, "ProjectAddError"), "the error never showed");
        Assert.Equal("Kitchen", Named<TextBox>(window, "ProjectAddName").Text);
    });

    [Fact]
    public Task Selecting_By_hand_puts_focus_in_Name() => OnUi(async () =>
    {
        var (window, _) = await OnProjects();
        await OpenByHand(window);

        await Until(window, () => Named<TextBox>(window, "ProjectAddName").IsFocused, "focus never moved to Name");
    });

    [Fact]
    public Task Opening_Add_project_with_Linear_not_connected_puts_focus_in_Name() => OnUi(async () =>
    {
        var (window, _) = await OnProjects("empty-no-linear");

        Click(window, "ProjectsAdd");

        await Until(window, () => Visible(window, "ProjectAddForm"), "the By hand form never showed");
        await Until(window, () => Named<TextBox>(window, "ProjectAddName").IsFocused, "focus never moved to Name");
    });

    [Fact]
    public Task Typing_a_target_date_shows_its_preview_and_a_bad_target_shows_the_error_and_disables_Save() => OnUi(async () =>
    {
        var (window, _) = await OnProjects();
        await OpenByHand(window);
        Named<TextBox>(window, "ProjectAddName").Text = "Kitchen";

        Named<TextBox>(window, "ProjectAddTarget").Text = "2026-12-05";
        Settle(window);
        Assert.Equal((true, false, true), (Visible(window, "ProjectAddTargetPreview"), Visible(window, "ProjectAddTargetError"), Named<Button>(window, "ProjectAddSave").IsEnabled));
        Assert.Equal("Sat 5 Dec 2026", Heard.Wrapper(Named<Border>(window, "ProjectAddTargetPreview")));

        Named<TextBox>(window, "ProjectAddTarget").Text = "someday";
        Settle(window);
        Assert.Equal((false, true, false), (Visible(window, "ProjectAddTargetPreview"), Visible(window, "ProjectAddTargetError"), Named<Button>(window, "ProjectAddSave").IsEnabled));

        Named<TextBox>(window, "ProjectAddTarget").Text = string.Empty;
        Settle(window);
        Assert.Equal((false, false, true), (Visible(window, "ProjectAddTargetPreview"), Visible(window, "ProjectAddTargetError"), Named<Button>(window, "ProjectAddSave").IsEnabled));
    });

    [Fact]
    public Task Enter_in_Name_saves_the_project() => OnUi(async () =>
    {
        var (window, shell) = await OnProjects();
        await OpenByHand(window);
        await Until(window, () => Named<TextBox>(window, "ProjectAddName").IsFocused, "focus never moved to Name");

        Named<TextBox>(window, "ProjectAddName").Text = "Kitchen";
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle(window);

        await Until(window, () => !shell.IsSheetOpen, "the sheet never closed after Enter");
        Assert.Equal("Kitchen", Assert.IsType<ProjectAttach>(Assert.Single(Server.ProjectWrites).Body).Name);
    });
}
