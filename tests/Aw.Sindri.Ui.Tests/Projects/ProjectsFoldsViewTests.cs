using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>The Projects page's Finished and Hidden folds (#2973): plain section headers matching the group headers and rows flush on the same grid.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ProjectsFoldsViewTests : FrameHost
{
    [Fact]
    public Task Fold_headers_match_the_group_headers_with_no_border_or_box() => OnUi(async () =>
    {
        Server.ProjectsAnswer = RouteAnswer.Api("projects", "mixed");
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.Projects.SetView(ProjectView.All);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading, "the Projects page never read the list");
        Settle(window);

        var groupHead = Named<Button>(window, "ProjectsGroupHead");
        var expectedFill = Assert.IsType<ISolidColorBrush>(groupHead.Background, exactMatch: false).Color;
        foreach (var foldName in (string[])["ProjectsFinished", "ProjectsHidden"])
        {
            var header = Named<Expander>(window, foldName).GetVisualDescendants().OfType<ToggleButton>().First(b => string.Equals(b.Name, "ExpanderHeader", StringComparison.Ordinal));
            Assert.Equal(new Thickness(0), header.BorderThickness);
            Assert.Equal(new CornerRadius(0), header.CornerRadius);
            Assert.Equal(groupHead.Bounds.Height, header.Bounds.Height);
            Assert.Equal(expectedFill, Assert.IsType<ISolidColorBrush>(header.Background, exactMatch: false).Color);
        }
    });

    [Fact]
    public Task Open_fold_rows_align_with_the_open_group_rows_without_a_box_or_inset() => OnUi(async () =>
    {
        Server.ProjectsAnswer = RouteAnswer.Api("projects", "mixed");
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.Projects.SetView(ProjectView.All);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading, "the Projects page never read the list");
        shell.Projects.Finished.Toggle();
        var fold = Named<Expander>(window, "ProjectsFinished");
        await Until(window, () => fold.IsExpanded && fold.GetVisualDescendants().OfType<Border>().Any(b => string.Equals(b.Name, "ProjectRowFrame", StringComparison.Ordinal) && b.IsEffectivelyVisible), "the Finished row never showed");
        Settle(window);

        var content = fold.GetVisualDescendants().OfType<Border>().First(b => string.Equals(b.Name, "ExpanderContent", StringComparison.Ordinal));
        Assert.Equal(new Thickness(0), content.BorderThickness);
        Assert.Equal(new Thickness(0), content.Padding);
        Assert.True(content.Background is null or ISolidColorBrush { Color.A: 0 });

        var openRow = Named<StackPanel>(window, "ProjectsList").GetVisualDescendants().OfType<Border>().First(b => string.Equals(b.Name, "ProjectRowFrame", StringComparison.Ordinal) && b.IsEffectivelyVisible);
        var finishedRow = fold.GetVisualDescendants().OfType<Border>().First(b => string.Equals(b.Name, "ProjectRowFrame", StringComparison.Ordinal) && b.IsEffectivelyVisible);
        var openPoint = openRow.TranslatePoint(default, window);
        var finishedPoint = finishedRow.TranslatePoint(default, window);
        Assert.True(openPoint.HasValue && finishedPoint.HasValue);
        Assert.Equal(openPoint.Value.X, finishedPoint.Value.X, 1);
    });

    [Fact]
    public Task Pointing_at_a_row_of_an_open_fold_leaves_its_header_unfilled() => OnUi(async () =>
    {
        Server.ProjectsAnswer = RouteAnswer.Api("projects", "mixed");
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.Projects.SetView(ProjectView.All);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading, "the Projects page never read the list");
        shell.Projects.Finished.Toggle();
        var fold = Named<Expander>(window, "ProjectsFinished");
        await Until(window, () => fold.IsExpanded && fold.GetVisualDescendants().OfType<Border>().Any(b => string.Equals(b.Name, "ProjectRowFrame", StringComparison.Ordinal) && b.IsEffectivelyVisible), "the Finished row never showed");
        Settle(window);
        var fill = fold.GetVisualDescendants().OfType<Border>().First(b => string.Equals(b.Name, "ToggleButtonBackground", StringComparison.Ordinal));
        var resting = Assert.IsType<ISolidColorBrush>(fill.Background, exactMatch: false).Color;
        var row = fold.GetVisualDescendants().OfType<Border>().First(b => string.Equals(b.Name, "ProjectRowFrame", StringComparison.Ordinal) && b.IsEffectivelyVisible);
        row.BringIntoView();
        Settle(window);

        window.MouseMove(row.TranslatePoint(new Point(40, 10), window) ?? default, RawInputModifiers.None);
        Settle(window);

        Assert.True(fold.IsPointerOver, "the pointer never reached the fold's row");
        Assert.Equal(resting, Assert.IsType<ISolidColorBrush>(fill.Background, exactMatch: false).Color);
    });
}
