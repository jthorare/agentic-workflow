using System.Net;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Projects;
using Aw.Sindri.Ui.Views.Projects;
using static Aw.Sindri.Ui.Tests.Projects.ProjectsFixture;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>Projects freshness bar and notes editor in the window (#2805): tooltip code, Connect/Retry action, unwarned viewer, accent-link Edit notes and Escape to cancel.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ProjectsFreshnessViewTests : FrameHost
{
    [Fact]
    public Task Failing_freshness_with_reconnect_shows_Connect_and_keeps_viewer_out_of_warning_text() => OnUi(async () =>
    {
        var list = Golden("mixed");
        list["freshness"] = new JsonArray(
            new JsonObject { ["source"] = "linear", ["state"] = "failing", ["text"] = "isn't connected", ["at"] = null, ["code"] = "SND-CONTEXT-002", ["reconnect"] = true });
        Server.ProjectsAnswer = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
        var (window, shell) = await Connected();
        shell.Projects.SetView(ProjectView.All);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading, "the Projects page never read the list");

        Assert.True(Visible(window, "ProjectsFreshnessAlert"));
        Assert.False(Visible(window, "ProjectsFreshness"));
        var problems = Named<TextBlock>(window, "ProjectsFreshnessProblems");
        Assert.Equal("Linear isn't connected", problems.Text);
        Assert.Equal("Linear: SND-CONTEXT-002", ToolTip.GetTip(problems) as string);
        Assert.Equal("Linear says you're Jo Smith", Named<TextBlock>(window, "ProjectsFreshnessOk").Text);
        Assert.DoesNotContain("failing", Named<TextBlock>(window, "ProjectsFreshnessOk").Classes, StringComparer.Ordinal);
        Assert.True(Visible(window, "ProjectsFreshnessReconnect"));
        Assert.False(Visible(window, "ProjectsFreshnessRetry"));

        Named<Button>(window, "ProjectsFreshnessReconnect").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.CurrentPage == PageId.Connections, "clicking Connect Linear never opened Connections");
    });

    [Fact]
    public Task Failing_freshness_without_reconnect_shows_Retry_and_clicking_it_reloads() => OnUi(async () =>
    {
        Server.ProjectsAnswer = RouteAnswer.Api("projects", "linear-failing");
        var (window, shell) = await Connected();
        shell.Projects.SetView(ProjectView.All);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading, "the Projects page never read the list");

        Assert.True(Visible(window, "ProjectsFreshnessRetry"));
        Assert.False(Visible(window, "ProjectsFreshnessReconnect"));
        Server.ProjectsAnswer = RouteAnswer.Api("projects", "mixed");

        Named<Button>(window, "ProjectsFreshnessRetry").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => !shell.Projects.FreshnessFailing, "clicking Retry never cleared the failing freshness");

        Assert.True(Visible(window, "ProjectsFreshness"));
        Assert.False(Visible(window, "ProjectsFreshnessAlert"));
    });

    [Fact]
    public Task Escape_in_the_notes_editor_cancels_the_edit_keeps_the_sheet_open_and_focuses_Edit_notes() => OnUi(async () =>
    {
        var (window, shell) = await Connected();
        shell.Projects.SetView(ProjectView.All);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading, "the Projects page never read the list");
        var row = shell.Projects.Groups.SelectMany(g => g.Cards).First(c => string.Equals(c.Name, "Checkout rewrite", StringComparison.Ordinal));
        shell.Projects.RequestOpen(row.Link);
        await Until(window, () => shell.ProjectSheet.IsShown && window.GetVisualDescendants().OfType<ProjectNotesEditor>().Any(n => n.IsEffectivelyVisible), "the sheet never drew its notes area");
        var notes = window.GetVisualDescendants().OfType<ProjectNotesEditor>().First(n => n.IsEffectivelyVisible);
        var editButton = Named<Button>(notes, "ProjectNotesEdit");
        Assert.Contains("accent-link", editButton.Classes, StringComparer.Ordinal);

        row.BeginEdit();
        await Until(window, () => Visible(notes, "ProjectNotesBox"), "the notes box never showed");
        Assert.False(Visible(notes, "ProjectNotesCounter"));
        var box = Named<TextBox>(notes, "ProjectNotesBox");
        _ = box.Focus(NavigationMethod.Tab);
        box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = box });
        Settle(window);

        Assert.Equal((false, true), (row.IsEditing, shell.IsSheetOpen));
        await Until(window, () => editButton.IsFocused, "focus never returned to Edit notes");
    });

    [Fact]
    public Task Escape_in_the_notes_editor_keeps_typed_text_and_the_open_box() => OnUi(async () =>
    {
        var (window, shell) = await Connected();
        shell.Projects.SetView(ProjectView.All);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading, "the Projects page never read the list");
        var row = shell.Projects.Groups.SelectMany(g => g.Cards).First(c => string.Equals(c.Name, "Checkout rewrite", StringComparison.Ordinal));
        shell.Projects.RequestOpen(row.Link);
        await Until(window, () => shell.ProjectSheet.IsShown && window.GetVisualDescendants().OfType<ProjectNotesEditor>().Any(n => n.IsEffectivelyVisible), "the sheet never drew its notes area");
        var notes = window.GetVisualDescendants().OfType<ProjectNotesEditor>().First(n => n.IsEffectivelyVisible);

        row.BeginEdit();
        row.Draft = "unsaved draft";
        await Until(window, () => Visible(notes, "ProjectNotesBox"), "the notes box never showed");
        var box = Named<TextBox>(notes, "ProjectNotesBox");
        _ = box.Focus(NavigationMethod.Tab);
        box.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape, Source = box });
        Settle(window);

        Assert.Equal((true, "unsaved draft", true), (row.IsEditing, row.Draft, shell.IsSheetOpen));
    });
}

