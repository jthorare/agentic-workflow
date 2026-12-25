using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Services;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Wall;
using Aw.Sindri.Ui.Views.Work;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Wall;

/// <summary>The empty Wall draws the view model's words (issue 6531).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class LiveWallEmptyStateViewTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task The_empty_wall_shows_the_running_sessions_heading_and_advice() =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(LiveWallEmptyStateViewTests).Assembly).Dispatch(() =>
        {
            using var wall = new LiveWallViewModel(new FakeSindriApi(), new WallLayoutStore(new Preferences(new InMemoryPreferencesStore())), new FakeTimeProvider(A.Noon), connector: null, () => "brd_1", isMac: true);
            var view = new LiveWallView { DataContext = wall };
            var window = new Window { Content = view, Width = 900, Height = 600 };
            try
            {
                window.Show();
                wall.SyncSessions([], new Uri("http://127.0.0.1:7410/"), running: 4);
                Dispatcher.UIThread.RunJobs();

                var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text).ToList();
                Assert.Contains(wall.EmptyTitle, texts, StringComparer.Ordinal);
                Assert.Contains(wall.EmptyText, texts, StringComparer.Ordinal);
                Assert.StartsWith("4 agent sessions", wall.EmptyTitle, StringComparison.Ordinal);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return Task.FromResult(true);
        }, Token);
}
