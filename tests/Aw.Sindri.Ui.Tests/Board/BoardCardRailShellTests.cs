using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The rail's keys in the whole window, where the shell moves a focus that was lost to its page (issue 6774).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardRailShellTests : FrameHost
{
    private const string Ready = """{"t":"ready","v":1,"host":{"socket":"s","session":"x","pane":"%0"}}""";
    private const string Screen = """{"t":"frame","seq":1,"rows":["> "],"cursor":{"x":2,"y":0},"w":60,"h":1,"alt":0,"inMode":0,"dead":0,"back":0,"hist":0}""";

    private static BoardCardView Card => BoardSamples.Card("crd_1", "To Do", "Plan the route");

    // a source that isn't connected yet: the read that says it is moves the shell's focus
    private static BoardSourceView NotConnected => BoardSamples.Github with { Usable = false };

    private readonly FakeTerminalConnector _connector = new() { Script = [Ready, Screen], StaysOpen = true };
    private readonly TaskCompletionSource<Result<CardWakeResult>> _answer = new();

    [Fact]
    public Task A_slow_resume_gives_the_terminal_the_keys_after_the_app_moved_the_focus() => OnRail(async (window, panel, shell) =>
    {
        await Resume(window, shell);

        await Until(window, () => panel.ChatTerminal.IsKeyboardFocusWithin);
        window.KeyPressQwerty(PhysicalKey.Q, RawInputModifiers.None);
        window.KeyTextInput("q");

        await Until(window, () => _connector.Sent.Any(static m => m.Contains("\"q\"", StringComparison.Ordinal)));
    });

    [Fact]
    public Task A_person_who_moved_the_focus_during_a_slow_resume_keeps_it() => OnRail(async (window, panel, shell) =>
    {
        await Resume(window, shell, meanwhile: () => window.KeyPressQwerty(PhysicalKey.F6, RawInputModifiers.None));

        await Until(window, () => shell.Board.DetailTerminal.State == ViewModels.Agents.TerminalState.Attached);
        await Task.Delay(50, Token);
        Settle(window);

        Assert.False(panel.ChatTerminal.IsKeyboardFocusWithin);
    });

    // a press whose answer takes a while: the button goes off, a board read comes in, and then Sindri answers
    private async Task Resume(Window window, ShellViewModel shell, Action? meanwhile = null)
    {
        var panel = Panel(window);
        var button = Named<Button>(panel, "DetailRailButton");
        var at = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        await Until(window, () => Server.Woken.Count == 1);
        Server.SeedBoards(BoardSamples.Board([Card], [], leftBehind: 0, BoardSamples.Github));
        await shell.Board.Refresh(new Uri("http://127.0.0.1:7410/"), Token);
        Settle(window);
        meanwhile?.Invoke();
        _answer.SetResult(new CardWakeResult(Server.Woken[0].RequestId, "resumed", Session: "claude-code/snd-9"));
    }

    private static BoardCardDetailPanel Panel(Window window) => window.GetVisualDescendants().OfType<BoardCardDetailPanel>().First(static p => p.IsEffectivelyVisible);

    private Task OnRail(Func<Window, BoardCardDetailPanel, ShellViewModel, Task> body) => OnUi(async () =>
    {
        Terminal = _connector;
        Server.SeedBoards(BoardSamples.Board([Card], [], leftBehind: 0, NotConnected));
        Server.Wake = _ => _answer.Task;
        var (window, shell) = await Connected(width: 1400, height: 900);
        _ = shell.OpenBoard();
        await shell.Board.CatchUp;
        Settle(window);
        // as a person opens it: the keys are on the card in its column
        _ = window.GetVisualDescendants().OfType<Border>().First(static b => b.Focusable && b.DataContext is BoardCardViewModel).Focus(NavigationMethod.Pointer);
        Settle(window);
        shell.Board.SelectCard(shell.Board.Columns.SelectMany(static c => c.Cards).Single());
        await shell.Board.LoadReplies(Token);
        await Until(window, () => window.GetVisualDescendants().OfType<BoardCardDetailPanel>().Any(static p => p.IsEffectivelyVisible));
        await body(window, Panel(window), shell);
    });
}
