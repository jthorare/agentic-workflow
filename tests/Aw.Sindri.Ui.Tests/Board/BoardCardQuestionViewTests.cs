using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>Issue 6351: the choices are buttons on the card, pressed with the keyboard, and the focus stays on the card after the answer.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardQuestionViewTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task A_choice_pressed_on_the_card_is_sent_and_the_card_keeps_the_focus() => OnBoard((window, face) =>
    {
        var revise = face.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), "revise", StringComparison.Ordinal));
        FrameFile.Save(window, "card-question");

        Assert.True(revise.Focus(NavigationMethod.Tab));
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle(window);

        Assert.Equal("revise", Assert.Single(_server.AnsweredSteps).Body.Choice);
        Assert.False(revise.IsEffectivelyVisible);
        Assert.Same(face, window.FocusManager?.GetFocusedElement());
        return Task.CompletedTask;
    });

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private async Task OnBoard(Func<Window, Border, Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardQuestionViewTests).Assembly).Dispatch(async () =>
        {
            CardQuestionSamples.Serve(_server);
            _server.SeedBoards(BoardSamples.Board([CardQuestionSamples.Waiting()], [], leftBehind: 0, BoardSamples.Github));
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1500, Height = 1000 };
            try
            {
                window.Show();
                Settle(window);
                await body(window, window.GetVisualDescendants().OfType<Border>().Single(static b => b.Classes.Contains("board-card") && b.DataContext is BoardCardViewModel));
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
