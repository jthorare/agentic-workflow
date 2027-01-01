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

    // the arrow of this card opens its pull request, so the number itself has to be pressable
    [Fact]
    public Task The_number_on_a_card_with_a_pull_request_opens_the_issue() => Press(static hub => new BoardView { DataContext = hub }, selects: false, "issue-link-card-with-pr", "#34", pull: true);

    [Fact]
    public async Task A_non_GitHub_issue_key_does_not_name_GitHub_in_its_accessible_name() =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardIssueLinkViewTests).Assembly).Dispatch(async () =>
        {
            var card = BoardSamples.Card("crd_1", "In Progress", "Fix the login", pr: null, issue: "ENG-123");
            _server.SeedBoards(BoardSamples.Board([card], [], leftBehind: 0, github: null));
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), _launcher, new FakeTerminalConnector());
            await hub.Refresh(_url, Token);
            var panel = new BoardCardDetailPanel { DataContext = hub };
            var window = new Window { Content = panel, Width = 520, Height = 820 };
            try
            {
                window.Show();
                hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single());
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                FrameFile.Save(window, "issue-link-non-github-panel");
                var button = Assert.Single(panel.GetVisualDescendants().OfType<Button>(), static b => string.Equals(b.Name, "DetailIssueOpen", StringComparison.Ordinal));
                Assert.False(button.IsEffectivelyVisible);
                Assert.Equal("Open issue ENG-123", AutomationProperties.GetName(button));
                Assert.Equal("Open issue ENG-123", ToolTip.GetTip(button) as string);
                var tag = Assert.Single(panel.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, "ENG-123", StringComparison.Ordinal));
                Assert.Equal("ENG-123", tag.Text);
                Assert.DoesNotContain(panel.GetVisualDescendants().OfType<Button>(), static b => AutomationProperties.GetName(b)?.Contains("on GitHub", StringComparison.Ordinal) == true);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private async Task Press(Func<BoardHubViewModel, Control> view, bool selects, string frame, string shown, bool pull = false) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardIssueLinkViewTests).Assembly).Dispatch(async () =>
        {
            var card = BoardSamples.Card("crd_1", "In Progress", "Fix the login", pull ? BoardSamples.Pr(42) : null, issue: "GH-34");
            _server.SeedBoards(BoardSamples.Board([card], [], leftBehind: 0, pull ? BoardSamples.Github : null));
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
