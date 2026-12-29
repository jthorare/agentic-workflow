using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The terminal in an open card's rail keeps the keyboard when sessions of other cards start and end (issue 7082).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardTypingTests
{
    private const string Ready = """{"t":"ready","v":1,"host":{"socket":"s","session":"x","pane":"%0"}}""";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task No_key_is_lost_while_another_cards_session_starts_and_ends() =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardTypingTests).Assembly).Dispatch(async () =>
        {
            var (server, connector) = (new FakeSindriApi(), new FakeTerminalConnector { Script = [Ready], StaysOpen = true });
            Seed(server, otherSessions: 0);
            using var hub = new BoardHubViewModel(server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), connector);
            await hub.Refresh(_url, Token);
            var panel = new BoardCardDetailPanel { DataContext = hub };
            var window = new Window { Content = panel, Width = 900, Height = 720 };
            try
            {
                window.Show();
                hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single(static c => string.Equals(c.Id, "crd_live", StringComparison.Ordinal)));
                await Until(window, () => hub.DetailTerminal.State == TerminalState.Attached, "the terminal never attached");
                _ = panel.ChatTerminal.Focus();
                hub.DetailTerminal.ClickPane();
                await Type(window, connector, keys: 1);

                Seed(server, otherSessions: 1);
                await hub.Refresh(_url, Token);
                await Type(window, connector, keys: 2);

                Seed(server, otherSessions: 0);
                await hub.Refresh(_url, Token);
                await Type(window, connector, keys: 3);

                Assert.True(panel.ChatTerminal.IsKeyboardFocusWithin);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private static void Seed(FakeSindriApi server, int otherSessions) => server.SeedBoards(BoardSamples.Board(
        [
            BoardSamples.Card("crd_other", "In Progress", "Rate limit the export", sessions: otherSessions),
            BoardSamples.Card("crd_live", "In Progress", "Trip planner dates", sessions: 1),
        ],
        [],
        leftBehind: 0,
        BoardSamples.Github));

    private static async Task Type(Window window, FakeTerminalConnector connector, int keys)
    {
        Settle(window);
        window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.A, "a");
        await Until(window, () => connector.Sent.Where(static m => m.Contains("\"a\"", StringComparison.Ordinal)).Take(keys + 1).Count() == keys, $"key {keys.ToString(System.Globalization.CultureInfo.InvariantCulture)} never reached the agent");
    }

    private static async Task Until(Window window, Func<bool> condition, string what)
    {
        for (var tries = 0; tries < 200 && !condition(); tries++)
        {
            await Task.Delay(10, Token);
            Settle(window);
        }

        Assert.True(condition(), what);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
