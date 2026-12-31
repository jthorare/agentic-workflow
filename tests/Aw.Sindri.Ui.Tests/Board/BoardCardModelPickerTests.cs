using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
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
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The opened card names its agent in the line above the terminal, and the button there switches it (issue 5696).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardCardModelPickerTests
{
    private const string Busy = "The card's agent is busy: a turn runs.";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private static readonly CardAgentSeatView _claude = new(Generation: 3, Occupant: "mate", State: "idle", Route: "wake", Provider: "claude-code");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null, "claude-code")]
    [InlineData("opus", "claude-code · opus")]
    public Task The_button_shows_the_agent_on_the_seat_also_without_a_run(string? model, string text) => OnCard(_claude with { Model = model }, (window, _, panel) =>
    {
        var button = PickerOf(panel);

        Assert.Equal((true, true, text), (button.IsEffectivelyVisible, button.IsEffectivelyEnabled, Shown(button)));
        Assert.False(Named<Button>(panel, "DetailOpenWorkflowRunButton").IsEffectivelyVisible);
        Assert.False(Named<Border>(panel, "DetailRunChip").IsEffectivelyVisible);
        FrameFile.Save(window, "card-agent" + (model is null ? string.Empty : "-model"));
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_card_without_an_agent_has_no_button() => OnCard(new CardAgentSeatView(Occupant: "none", State: "none", Route: "wake"), async (window, hub, panel) =>
    {
        Assert.DoesNotContain(panel.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && string.Equals(b.Name, "PickerButton", StringComparison.Ordinal));

        _server.CardReplies = _server.CardReplies with { Agent = _claude };   // the agent came
        await hub.LoadReplies(Token);
        Settle(window);
        Assert.True(PickerOf(panel).IsEffectivelyVisible);
    });

    [Theory]
    [InlineData("claude-code", "claude-code")]
    [InlineData(null, "Agent")]
    public Task On_a_running_step_the_button_is_off_and_says_why(string? provider, string text) => OnCard(_claude with { Occupant = "step", State = "working", Provider = provider }, (window, _, panel) =>
    {
        var button = PickerOf(panel);
        const string Why = "A running step can't be switched yet";

        Assert.Equal((true, false, text), (button.IsEffectivelyVisible, button.IsEffectivelyEnabled, Shown(button)));
        Assert.Equal((Why, Why, true), (ToolTip.GetTip(button), AutomationProperties.GetHelpText(button), ToolTip.GetShowOnDisabled(button)));
        FrameFile.Save(window, "card-agent-step");
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task With_a_run_the_chip_the_button_and_open_run_all_have_room(bool wide) => OnCard(_claude with { Model = "a-model-with-a-long-name" }, async (window, _, panel) =>
    {
        var root = Named<Border>(panel, "BoardCardDetailRoot");
        await Until(window, () => root.Classes.Contains("chat-open") == wide);
        FrameFile.Save(window, wide ? "card-agent-run" : "card-agent-run-narrow");
        var (chip, button, open) = (Named<Border>(panel, "DetailRunChip"), PickerOf(panel), Named<Button>(panel, "DetailOpenWorkflowRunButton"));

        Assert.All<Control>([chip, button, open], c =>
        {
            Assert.True(c.IsEffectivelyVisible && c.Bounds.Width > 40, string.Create(CultureInfo.InvariantCulture, $"{c.Name} is {c.Bounds.Width} wide"));
            Assert.InRange(c.TranslatePoint(new(c.Bounds.Width, 0), root)!.Value.X, 0, root.Bounds.Width);
        });
        var (left, right) = (button.TranslatePoint(new(button.Bounds.Width, button.Bounds.Height / 2), root)!.Value, open.TranslatePoint(new(0, open.Bounds.Height / 2), root)!.Value);
        Assert.Equal(wide, left.X <= right.X && Math.Abs(left.Y - right.Y) < 4);
    }, run: true, screen: wide);

    [Fact]
    public Task A_choice_sends_the_agent_and_the_seat_number_and_shows_at_once() => OnCard(_claude, async (window, _, panel) =>
    {
        var answer = new TaskCompletionSource<Result<CardWakeResult>>();
        _server.Wake = _ => answer.Task;
        await Open(window, panel);
        Frames(window, "card-agent-open");

        Row(panel, "Codex").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        var sent = Assert.Single(_server.Woken);
        Assert.Equal(("crd_1", "codex", 3L, "owner", string.Empty), (sent.Card, sent.Provider, sent.ExpectSeat, sent.Source, sent.Text));
        Assert.Equal("codex", Shown(PickerOf(panel)));

        answer.SetResult(new CardWakeResult(sent.RequestId, "started"));
        Settle(window);
        Assert.Equal("codex", Shown(PickerOf(panel)));
    });

    [Fact]
    public Task A_refusal_puts_the_old_name_back_and_shows_its_words() => OnCard(_claude, async (window, hub, panel) =>
    {
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("SND-WAKE-004", ErrorKind.Conflict, Busy));
        await Open(window, panel);

        Row(panel, "Codex").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Until(window, () => hub.SelectedCard!.HasNote);

        Assert.Equal("codex", Assert.Single(_server.Woken).Provider);
        Assert.Equal("claude-code", Shown(PickerOf(panel)));
        Assert.Contains(panel.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && t.Classes.Contains("error") && string.Equals(t.Text, Busy, StringComparison.Ordinal));
        FrameFile.Save(window, "card-agent-refused");
    });

    [Fact]
    public Task An_agent_that_cannot_start_says_why_and_is_not_sent() => OnCard(_claude, async (window, _, panel) =>
    {
        await Open(window, panel);
        var row = Row(panel, "Antigravity");

        Assert.True(row.IsUnavailable);
        Assert.NotEqual(Words(Row(panel, "Codex")), Words(row));
        Assert.StartsWith("not signed in", AutomationProperties.GetHelpText(row), StringComparison.Ordinal);
        Assert.True(row.Focus(NavigationMethod.Tab));
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle(window);

        Assert.Empty(_server.Woken);
        Assert.Equal("claude-code", Shown(PickerOf(panel)));
    });

    [Fact]
    public Task The_keyboard_opens_moves_chooses_and_closes() => OnCard(_claude, async (window, _, panel) =>
    {
        var button = PickerOf(panel);
        Assert.True(button.Focus(NavigationMethod.Tab));
        Key(window, PhysicalKey.Enter);
        await Until(window, () => HasKeys(panel, "Claude Code"));   // the agent that sits there
        Assert.Equal("Agents", AutomationProperties.GetName(InList<ListPicker>(panel).Single()));

        Key(window, PhysicalKey.Escape);
        await Until(window, () => button.IsFocused);
        Assert.Equal((false, true), (button.Flyout!.IsOpen, panel.IsEffectivelyVisible));
        Assert.Empty(_server.Woken);

        Key(window, PhysicalKey.Enter);
        await Until(window, () => HasKeys(panel, "Claude Code"));
        Key(window, PhysicalKey.ArrowDown);
        Assert.True(HasKeys(panel, "Codex"));
        Key(window, PhysicalKey.Enter);
        await Until(window, () => button.IsFocused);

        Assert.Equal("codex", Assert.Single(_server.Woken).Provider);
        Assert.Equal((false, "codex"), (button.Flyout!.IsOpen, Shown(button)));
    });

    [Fact]
    public Task A_lost_answer_sends_the_same_request_again_and_a_plain_refusal_a_new_one() => OnCard(_claude, async (_, hub, _) =>
    {
        await hub.CardAgent.Load(Token);
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("lost", ErrorKind.Conflict, "No answer."));
        await hub.CardAgent.Choose("codex", Token);
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("SND-WAKE-099", ErrorKind.Conflict, "Not built."));
        await hub.CardAgent.Choose("codex", Token);
        await hub.CardAgent.Choose("codex", Token);

        Assert.Equal(3, _server.Woken.Count);
        Assert.Equal(_server.Woken[0], _server.Woken[1]);
        Assert.NotEqual(_server.Woken[1].RequestId, _server.Woken[2].RequestId, StringComparer.Ordinal);
    });

    [Fact]
    public Task Escape_from_a_failed_list_stays_in_the_picker_and_locking_closes_it() => OnCard(_claude, async (window, hub, panel) =>
    {
        var bubbled = false;
        window.AddHandler(InputElement.KeyDownEvent, (_, e) => bubbled |= e.Key == Avalonia.Input.Key.Escape);
        _server.ChoicesError = new Error("SND-X", ErrorKind.Conflict, "Sindri is starting.");
        var button = PickerOf(panel);
        button.Flyout!.ShowAt(button);
        await Until(window, () => InList<Button>(panel).Any(static b => b.IsFocused && string.Equals(b.Name, "PickerTryAgain", StringComparison.Ordinal)));

        Key(window, PhysicalKey.Escape);
        await Until(window, () => !button.Flyout!.IsOpen);
        Assert.False(bubbled);

        _server.ChoicesError = null;
        await Open(window, panel);
        _server.CardReplies = _server.CardReplies with { Agent = _claude with { Occupant = "step", State = "working" } };
        await hub.LoadReplies(Token);
        Settle(window);
        Assert.False(button.Flyout!.IsOpen);
    });

    private static Button PickerOf(Control panel) => Named<Button>(panel, "PickerButton");

    private static string? Shown(Button button) => Named<TextBlock>(button, "PickerText").Text;

    private static IEnumerable<T> InList<T>(Control panel)
        where T : Control => ((Control)((Flyout)PickerOf(panel).Flyout!).Content!).GetVisualDescendants().OfType<T>();

    private static SelectableTile Row(Control panel, string name) => InList<SelectableTile>(panel).Single(t => string.Equals(AutomationProperties.GetName(t), name, StringComparison.Ordinal));

    private static IBrush? Words(SelectableTile row) => row.GetVisualDescendants().OfType<TextBlock>().First(static t => t.Text is { Length: > 0 }).Foreground;

    private static bool HasKeys(Control panel, string name) => InList<SelectableTile>(panel).Any(t => t.IsFocused && string.Equals(AutomationProperties.GetName(t), name, StringComparison.Ordinal));

    private static T Named<T>(Control root, string name)
        where T : Control => root.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static async Task Open(Window window, Control panel)
    {
        var flyout = (Flyout)PickerOf(panel).Flyout!;
        flyout.ShowAt(PickerOf(panel));
        await Until(window, () =>
        {
            TopLevel.GetTopLevel((Control)flyout.Content!)?.UpdateLayout();
            return InList<SelectableTile>(panel).ToList() is { Count: > 0 } tiles
                && tiles.TrueForAll(static t => t.GetVisualDescendants().OfType<TextBlock>().Any(static b => b.Text is { Length: > 0 }));
        });
    }

    private static void Key(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Settle(window);
    }

    private static void Frames(Window window, string name)
    {
        FrameFile.Save(window, name);
        window.RequestedThemeVariant = ThemeVariant.Light;
        Settle(window);
        FrameFile.Save(window, name + "-light");
        window.RequestedThemeVariant = ThemeVariant.Dark;
        Settle(window);
    }

    private static async Task Until(Window window, Func<bool> done)
    {
        for (var tries = 0; tries < 100 && !done(); tries++)
        {
            await Task.Delay(20, Token);
            Settle(window);
        }

        Assert.True(done());
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private async Task OnCard(CardAgentSeatView seat, Func<Window, BoardHubViewModel, BoardCardDetailPanel, Task> body, bool run = false, bool screen = false) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardModelPickerTests).Assembly).Dispatch(async () =>
        {
            var card = BoardSamples.Card("crd_1", "In Progress", "Plan the route", sessions: screen ? 1 : 0);
            _server.SeedBoards(BoardSamples.Board(
                [run ? card with { LatestRun = new BoardCardRunSummaryView("build@1:1", "build", "succeeded", Error: null, BoardSamples.Noon, BoardSamples.Noon) } : card], [], leftBehind: 0, BoardSamples.Github));
            _server.CardReplies = FakeSindriApi.NoAgentRead with { Agent = seat };
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), new FakeTerminalConnector { StaysOpen = true });
            await hub.Refresh(_url, Token);
            var panel = new BoardCardDetailPanel { DataContext = hub };
            var window = new Window { Content = panel, Width = 520, Height = 720 };
            try
            {
                window.Show();
                hub.SelectCard(hub.Columns.SelectMany(static c => c.Cards).Single());
                await hub.LoadReplies(Token);
                Settle(window);
                await body(window, hub, panel);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
