using Avalonia;
using Avalonia.Controls;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Reviews;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Shell;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>Shared headless helpers for the PR review page tests in this folder.</summary>
public abstract class ReviewPageFrameHost : FrameHost
{
    protected ReviewPageFrameHost()
    {
    }

    private protected async Task<(ShellWindow Window, ShellViewModel Shell)> OnPage(double width)
    {
        var (window, shell) = await Connected(width: width, height: 900);
        shell.Navigate(DeepLink.ForReview("acme/api", 2071));
        await Until(window, () => shell.IsReviewPageShown && shell.ReviewPage.State == ReviewPageState.Ready && Visible(window, "ReviewPanelColumn"), "the review page never showed");
        return (window, shell);
    }

    private protected static Point Origin(Control control, Visual within) =>
        control.TranslatePoint(default, within) ?? throw new InvalidOperationException(control.Name);
}
