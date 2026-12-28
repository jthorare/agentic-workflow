using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The link to a card's GitHub issue is on the screen, on the card and on top of its panel, and a press opens it (issue 7160).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardIssueLinkViewTests
{
    private const string Name = "Open issue #34 on GitHub";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();
    private readonly FakeLauncher _launcher = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task The_arrow_on_the_card_opens_the_issue() => Press(static hub => new BoardView { DataContext = hub }, selects: false, "issue-link-card", "↗");

    [Fact]
    public Task The_number_on_top_of_the_panel_opens_the_issue() => Press(static hub => new BoardCardDetailPanel { DataContext = hub }, selects: true, "issue-link-panel", "#34 ↗");

    private async Task Press(Func<BoardHubViewModel, Control> view, bool selects, string frame, string shown) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardIssueLinkViewTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "In Progress", "Fix the login", issue: "GH-34")], [], leftBehind: 0, github: null));
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), _launcher, new FakeTerminalConnector());
            await hub.Refresh(_url, Token);
            var content = view(hub);
            var window = new Window { Content = content, Width = selects ? 520 : 1400, Height = 820 };
            try
            {
                window.Show();
                if (selects)
                {
                    hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single());
                }

                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                FrameFile.Save(window, frame);
                var link = Assert.Single(content.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), Name, StringComparison.Ordinal));
                Assert.Equal(shown, link.Content as string);
                link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(["https://github.com/acme/app/issues/34"], _launcher.Opened);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
