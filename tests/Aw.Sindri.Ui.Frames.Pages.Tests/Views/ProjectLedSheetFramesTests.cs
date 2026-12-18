using System.Net;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Pages.Tests.Views;

/// <summary>#4509 PR 2: the sheet of a Linear project the owner leads draws Edit, and its form holds the branches, work items and notes boxes with the "in Linear" line, never the links or target box.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ProjectLedSheetFramesTests : FrameHost
{
    private const string Attached = "prj_00000000000000000000000008";
    private const string Led = "linear:project/00000000-0000-4000-8000-000000000001";

    private static bool Shown(Window window, string name) =>
        window.GetVisualDescendants().OfType<Control>().Any(c => string.Equals(c.Name, name, StringComparison.Ordinal) && c.IsEffectivelyVisible);

    private async Task<(ShellWindow Window, ShellViewModel Shell)> OnSheet(string id)
    {
        Server.ProjectAnswers[Led] = new RouteAnswer(HttpStatusCode.OK,
            GoldenFiles.Api("projects-id", "attached").Replace(Attached, Led, StringComparison.Ordinal).Replace("\"origin\": \"attached\"", "\"origin\": \"led\"", StringComparison.Ordinal));
        var (window, shell) = await Connected(width: 1440, height: 900);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading, "the Projects page never read the list");
        shell.Projects.RequestOpen(new DeepLink(DeepLinkKind.Project, Uri.EscapeDataString(id)));
        await Until(window, () => shell.ProjectSheet.IsShown, "the project sheet never showed");
        return (window, shell);
    }

    [Fact]
    public Task A_led_sheet_draws_Edit_and_its_form_holds_the_typed_sources_and_the_Linear_line_but_no_links_or_target_box_4509() => OnUi(async () =>
    {
        var (window, shell) = await OnSheet(Led);
        var edit = Shown(window, "ProjectEdit");

        shell.ProjectSheet.BeginEdit();
        Settle(window);

        Assert.True(edit);
        Assert.Equal((true, true, true, true), (Shown(window, "ProjectEditBranches"), Shown(window, "ProjectEditItems"), Shown(window, "ProjectEditNotes"), Shown(window, "ProjectEditInLinear")));
        Assert.Equal((false, false, false), (Shown(window, "ProjectEditLinks"), Shown(window, "ProjectEditTarget"), Shown(window, "ProjectEditName")));
    });

    [Fact]
    public Task An_attached_sheet_keeps_its_links_and_target_boxes_and_has_no_Linear_line_4509() => OnUi(async () =>
    {
        var (window, shell) = await OnSheet(Attached);

        shell.ProjectSheet.BeginEdit();
        Settle(window);

        Assert.Equal((true, true, true, true), (Shown(window, "ProjectEditLinks"), Shown(window, "ProjectEditTarget"), Shown(window, "ProjectEditBranches"), Shown(window, "ProjectEditItems")));
        Assert.False(Shown(window, "ProjectEditInLinear"));
    });
}
