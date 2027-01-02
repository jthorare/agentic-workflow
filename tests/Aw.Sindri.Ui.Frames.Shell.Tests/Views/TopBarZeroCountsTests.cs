using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Frames.Shell.Tests.Views;

/// <summary>The top bar hides every zero count badge in both Home layouts while Home's in-page filter tabs keep showing "0" (#4286).</summary>
[Lane(TestLane.Integration)]
public sealed class TopBarZeroCountsTests : FrameHost
{
    private static readonly PageId[] _counted = [PageId.Home, PageId.Work, PageId.Agents, PageId.Reviews];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Zero_counts_leave_every_top_bar_tab_badge_hidden(bool homeAsRows) => OnUi(async () =>
    {
        Server.HomeFirstPage = RouteAnswer.Api("home", "empty");
        Server.QueueView = RouteAnswer.UiScenarios("queue", "empty");
        Server.ReviewsAnswer = RouteAnswer.Api("reviews", "empty");
        Server.Current = A.Status() with { Sessions = new SessionCountsView(Live: 0, Asking: 0, Problems: 0) };

        var (window, shell) = await Connected(s => !s.Reviews.IsLoading && s.Health.Sessions is not null, width: 1280, height: 800);
        if (homeAsRows)
        {
            await shell.ShowHomeAsRows(rows: true);
            Settle(window);
        }

        var nav = Named<ListBox>(window, "Navigation");
        foreach (var page in _counted)
        {
            var id = "NavCount." + page;
            // The id is on the count's box, which holds the words.
            var badge = nav.GetVisualDescendants().OfType<Border>().First(b => string.Equals(AutomationProperties.GetAutomationId(b), id, StringComparison.Ordinal));
            Assert.False(badge.IsEffectivelyVisible, id + " showed a zero count badge");
            Assert.Equal(string.Empty, Assert.IsType<TextBlock>(badge.Child).Text);
        }

        if (homeAsRows)
        {
            TextBlock[] tabCounts =
            [
                .. Named<ItemsControl>(window, "HomeTabs").GetVisualDescendants().OfType<TextBlock>()
                    .Where(t => t.IsEffectivelyVisible && string.Equals(t.Text, "0", StringComparison.Ordinal)),
            ];
            Assert.True(tabCounts.Length >= _counted.Length, "Home's in-page filter tabs stopped showing 0");
        }
    });
}
