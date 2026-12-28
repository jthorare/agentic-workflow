using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Reviews;
using Aw.Sindri.Ui.Views.Controls;
using Aw.Sindri.Ui.Views.Reviews;

namespace Aw.Sindri.Ui.Tests.ReviewChat;

/// <summary>The real review chat pane in a window (#7056): the terminal it starts gets the columns and rows the pane shows, and follows the pane's width and the window's height.</summary>
[Lane(TestLane.Integration)]
public sealed class ReviewChatPaneFitTests
{
    [Fact]
    public async Task The_started_terminal_has_the_panes_size_and_follows_it()
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ReviewChatPaneFitTests).Assembly).Dispatch(async () =>
        {
            var fake = new FakeSindriApi { SetupGate = new TaskCompletionSource() };
            var terminal = new FakeTerminalConnector { Script = ["""{"t":"ready","v":1}"""], StaysOpen = true };
            using var chat = new ReviewChatViewModel(fake, new Preferences(new InMemoryPreferencesStore()), terminal, () => "act0123456789abc");
            chat.Bind(new Uri("http://127.0.0.1:7474"), "acme/demo", 7, "https://github.com/acme/demo/pull/7", "Add retry budget");
            var window = new Window { Content = new ReviewChatPane { DataContext = chat }, Width = 1280, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                Press(window, "ReviewChatStartButton");
                Settle(window);   // Sindri takes a moment to start the agent: the terminal is laid out before its socket opens
                fake.SetupGate.SetResult();
                await Follows(window, terminal, "the started terminal never got the pane's size");

                chat.DragWidth(chat.Width + 120);
                await Follows(window, terminal, "the terminal never followed the wider pane");
                window.Height = 600;
                await Follows(window, terminal, "the terminal never followed the smaller window");
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, TestContext.Current.CancellationToken);
    }

    // The last size the socket got is the one the drawing area fits now.
    private static async Task Follows(Window window, FakeTerminalConnector terminal, string otherwise)
    {
        for (var i = 0; i < 100; i++)
        {
            Settle(window);
            if (terminal.Sent.LastOrDefault(static m => m.Contains("\"size\"", StringComparison.Ordinal)) is { } last && string.Equals(last, Fitting(window), StringComparison.Ordinal))
            {
                return;
            }

            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.Fail($"{otherwise}: it fits {Fitting(window)}, sent [{string.Join(", ", terminal.Sent)}]");
    }

    private static string Fitting(Window window)
    {
        var pane = window.GetVisualDescendants().OfType<TerminalPaneControl>().Single();
        return TerminalSocketMessages.Size((int)(pane.Bounds.Width / pane.CellSize.Width), (int)(pane.Bounds.Height / pane.CellSize.Height));
    }

    private static void Press(Window window, string name) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => string.Equals(b.Name, name, StringComparison.Ordinal)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
