using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Reviews;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Tests.ReviewPage;

/// <summary>The finding card in the window (issue 6742): the comment is on screen before a post, and each button does its thing.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ReviewFindingViewTests : FrameHost
{
    private const string Comment = "This loses the second write.";

    private async Task<ShellWindow> OnFinding()
    {
        var finding = ReviewFindingsRun.Finding("src/Api/A/A.Core/X.cs", 12, "issue", "Loses data.");
        finding["comment"] = Comment;
        ReviewFindingsRun.Serve(Server, "succeeded", findings: finding);
        var (window, shell) = await Connected(width: 1440, height: 900);
        shell.Navigate(DeepLink.ForReview("acme/api", 2071));
        await Until(window, () => shell.IsReviewPageShown && shell.ReviewPage.State == ReviewPageState.Ready && Visible(window, "ReviewFindingPost"), "the finding never showed");
        return window;
    }

    private static void Click(ShellWindow window, string name) => Named<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public Task The_comment_is_shown_and_Edit_Dismiss_Undo_and_Post_are_bound() => OnUi(async () =>
    {
        var window = await OnFinding();
        Assert.True(Visible(window, "ReviewFindingComment"), "the comment to post is not on screen");
        Assert.Equal(Comment, Named<TextBlock>(window, "ReviewFindingComment").Text);

        Click(window, "ReviewFindingEdit");
        await Until(window, () => Visible(window, "ReviewFindingText"), "Edit opened no box");

        Click(window, "ReviewFindingDismiss");
        await Until(window, () => Visible(window, "ReviewFindingUndo"), "Dismiss folded nothing");

        Click(window, "ReviewFindingUndo");
        await Until(window, () => Visible(window, "ReviewFindingPost"), "Undo brought nothing back");

        Click(window, "ReviewFindingPost");
        await Until(window, () => Server.FindingSends.Count == 1, "Post sent nothing");
    });
}
