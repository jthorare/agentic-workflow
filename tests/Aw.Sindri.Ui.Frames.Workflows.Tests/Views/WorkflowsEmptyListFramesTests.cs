using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>The Workflows list's column heads (Name, Trigger, Last run, ...) belong to its rows: an empty list shows its empty state and no heads over nothing (#4659).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowsEmptyListFramesTests : FrameHost
{
    [Fact]
    public Task An_empty_list_shows_no_column_heads() => OnUi(async () =>
    {
        Server.WorkflowsAnswer = RouteAnswer.Api("workflows", "list-empty");
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.ShowsEmpty && Visible(window, "WorkflowsEmpty"), "the empty state never showed");

        Assert.False(Visible(window, "WorkflowColumns"), "the column heads show over an empty list");
    });

    [Fact]
    public Task A_list_with_rows_shows_its_column_heads() => OnUi(async () =>
    {
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0 && Visible(window, "WorkflowRows"), "the list never showed");

        Assert.True(Visible(window, "WorkflowColumns"), "the column heads are gone from a list with rows");
    });
}
