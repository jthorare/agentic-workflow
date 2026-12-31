using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The card panel says that the agent is starting, and then why none did (issue 6086).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardStartViewTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_panel_shows_a_starting_agent_and_then_the_reason_of_a_refusal() =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardStartViewTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "To Do", "Plan the route")], [], leftBehind: 0, github: null));
            var held = new TaskCompletionSource<Result<CardWakeResult>>();
            _server.Wake = _ => held.Task;
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), new FakeTerminalConnector());
            await hub.Refresh(_url, Token);
            var panel = new BoardCardDetailPanel { DataContext = hub };
            var window = new Window { Content = panel, Width = 520, Height = 820 };
            try
            {
                window.Show();
                var card = hub.Columns.SelectMany(static c => c.Cards).Single();
                hub.SelectCard(card);
                var start = card.Start(Token);
                Assert.Contains(Labels.BoardStartingAgent, Texts(window), StringComparer.Ordinal);
                FrameFile.Save(window, "card-start-starting");

                held.SetResult(new Error("SND-WAKE-099", ErrorKind.Unavailable, "Waking a card's agent is not built yet"));
                await start;

                Assert.Contains(Labels.CardStartNotBuilt, Texts(window), StringComparer.Ordinal);
                Assert.DoesNotContain(Labels.BoardStartingAgent, Texts(window), StringComparer.Ordinal);
                FrameFile.Save(window, "card-start-refused");
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private static List<string?> Texts(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
        return [.. window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text)];
    }
}
