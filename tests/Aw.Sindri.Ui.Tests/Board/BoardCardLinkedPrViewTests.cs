using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A pull request that was linked by hand is on the screen, on the card and in its panel, while Sindri reads no pull requests.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardLinkedPrViewTests
{
    private const string Unknown = "PR state unknown";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task The_card_shows_the_linked_pull_request_and_a_link_button() => OnBoard(static hub => new BoardView { DataContext = hub }, selects: false, "linked-pr-card", static view =>
    {
        var texts = Texts(view);
        Assert.Contains("acme/app#42", texts, StringComparer.Ordinal);
        Assert.Contains(Unknown, texts, StringComparer.Ordinal);
        Assert.Contains(Buttons(view), static b => string.Equals(b.Content as string, "↗", StringComparison.Ordinal));
    });

    [Fact]
    public Task The_panel_shows_the_linked_pull_request_and_offers_no_Start() => OnBoard(static hub => new BoardCardDetailPanel { DataContext = hub }, selects: true, "linked-pr-panel", static panel =>
    {
        var texts = Texts(panel);
        Assert.Contains("#42", texts, StringComparer.Ordinal);
        Assert.Contains(Unknown, texts, StringComparer.Ordinal);
        Assert.Contains(Buttons(panel), static b => string.Equals(b.Content as string, Labels.BoardDetailOpen, StringComparison.Ordinal) && b.IsEffectivelyEnabled);
        Assert.DoesNotContain(Buttons(panel), static b => string.Equals(b.Content as string, Labels.BoardStartCard, StringComparison.Ordinal));
    });

    private static List<string?> Texts(Control root) => [.. root.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text)];

    private static List<Button> Buttons(Control root) => [.. root.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible)];

    private async Task OnBoard(Func<BoardHubViewModel, Control> view, bool selects, string frame, Action<Control> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardLinkedPrViewTests).Assembly).Dispatch(async () =>
        {
            var served = BoardSamples.Card("crd_1", "In Review", "Fix the login", issue: "#7");
            _server.SeedBoards(BoardSamples.Board([served with { Card = served.Card with { PrimaryPr = "acme/app#42" } }], [], leftBehind: 0, github: null));
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), new FakeTerminalConnector());
            await hub.Refresh(_url, Token);
            var content = view(hub);
            var window = new Window { Content = content, Width = selects ? 520 : 1400, Height = 820 };
            try
            {
                window.Show();
                if (selects)
                {
                    hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single());
                    hub.ShowDetailPropertiesTab();
                }

                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                FrameFile.Save(window, frame);
                body(content);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
