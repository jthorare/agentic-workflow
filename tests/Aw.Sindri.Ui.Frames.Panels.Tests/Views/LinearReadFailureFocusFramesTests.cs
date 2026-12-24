using System.Net;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Frames.Panels.Tests.Views;

/// <summary>Work > Linear in the window after a failed read (#5259): a failed "Show more" brings its line into reach, and a Retry that works doesn't drop the keyboard focus.</summary>
[Lane(TestLane.Integration)]
public sealed class LinearReadFailureFocusFramesTests : FrameHost
{
    private static readonly RouteAnswer _failed = RouteAnswer.Problem(HttpStatusCode.ServiceUnavailable, "SND-LEDGER-002", "the ledger is busy");

    private static void Press(Window window, string button)
    {
        var pressed = Named<Button>(window, button);
        _ = pressed.Focus(NavigationMethod.Tab);
        pressed.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Settle(window);
    }

    [Fact]
    public Task A_failed_Show_more_moves_focus_to_the_lines_Retry_and_a_Retry_that_works_moves_it_to_the_first_row() => OnUi(async () =>
    {
        var first = JsonNode.Parse(GoldenFiles.Api("linear-issues", "mine"))!; // why: the golden is a JSON document
        (first["next"], first["total"]) = ("cursor-1", 60);
        var page = new RouteAnswer(HttpStatusCode.OK, first.ToJsonString());
        var teams = RouteAnswer.Api("linear-issues", "teams-page2");
        var down = false;
        Server.LinearIssuesFor = query => down ? _failed : string.Equals(query.Group, "teams", StringComparison.Ordinal) ? teams : page;
        var (window, shell) = await Connected(width: 1280, height: 500);
        shell.GoTo(PageId.Work);
        shell.Linear.Choose(linear: true);
        await Until(window, () => shell.Linear.HasMore && Visible(window, "LinearShowMore"), "no Show more");
        down = true;

        Press(window, "LinearShowMore");

        await Until(window, () => Named<Button>(window, "LinearReadRetry").IsFocused, "the line's Retry never got focus");
        down = false;

        Press(window, "LinearReadRetry");

        await Until(window, () => !shell.Linear.ShowsReadProblem && Named<Button>(window, "LinearRowTitle").IsFocused, "focus was dropped after Retry");
    });
}
