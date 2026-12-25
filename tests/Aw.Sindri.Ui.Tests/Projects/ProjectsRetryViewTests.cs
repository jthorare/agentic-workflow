using System.Net;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>The Projects page's read-failure row in the window (#3063): plain words with a code tooltip and a Retry button that reads again.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ProjectsRetryViewTests : FrameHost
{
    [Fact]
    public Task A_failed_read_shows_Retry_without_a_raw_code_and_clicking_it_reads_again() => OnUi(async () =>
    {
        Server.ProjectsAnswer = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-API-011", "The views have not caught up");
        var (window, shell) = await Connected();
        shell.Projects.SetView(ViewModels.Projects.ProjectView.All);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading, "the Projects page never finished the failed read");

        Assert.True(Visible(window, "ProjectsErrorRow"));
        Assert.True(Visible(window, "ProjectsRetry"));
        var error = Named<TextBlock>(window, "ProjectsError");
        Assert.DoesNotContain("SND-API-011", error.Text ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal("SND-API-011: The views have not caught up", ToolTip.GetTip(error) as string);
        var retry = Named<Button>(window, "ProjectsRetry");
        Assert.Equal("Retry", Heard.Name(retry));

        Server.ProjectsAnswer = RouteAnswer.Api("projects", "mixed");
        retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => shell.Projects.Error.Length == 0 && shell.Projects.Groups.Count > 0, "clicking Retry never reloaded the projects");

        Assert.False(Visible(window, "ProjectsErrorRow"));
    });
}
