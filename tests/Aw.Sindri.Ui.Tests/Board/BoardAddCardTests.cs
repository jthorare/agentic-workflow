using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>One pasted message makes a card, and "Add and start" starts its agent on that card (issue 6774, F23).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardAddCardTests
{
    private const string Message = "Fix the gate\r\nIt says no twice.\n\nSee the log.";

    private const string Added = "The owner added to the card's notes. Read the card and go on.";

    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task The_first_line_is_the_title_and_the_rest_the_notes() => OnBoard(async (window, hub) =>
    {
        _ = Draft(window, hub, Message);

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Until(window, () => _server.DetailSaves.Count == 1);

        Assert.Equal("Fix the gate", Assert.Single(_server.AddedCards).Title);
        Assert.Equal("It says no twice.\n\nSee the log.", _server.DetailSaves[0].Notes);
        Assert.Empty(_server.Woken);
    });

    [Fact]
    public Task Shift_and_Enter_makes_a_new_line_and_adds_nothing() => OnBoard((window, hub) =>
    {
        var box = Draft(window, hub, "Fix the gate");
        box.CaretIndex = box.Text!.Length;

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.Shift);
        Settle(window);

        Assert.Empty(_server.AddedCards);
        Assert.Contains('\n', box.Text);
        return Task.CompletedTask;
    });

    // the server puts the card's title and notes into the first message of its agent, so the Start carries no text (CardOpening.Of)
    [Theory]
    [InlineData("button")]
    [InlineData("control")]
    [InlineData("meta")]
    public Task Add_and_start_writes_the_notes_then_starts_one_agent(string how) => OnBoard(async (window, hub) =>
    {
        _ = Draft(window, hub, Message);

        if (string.Equals(how, "button", StringComparison.Ordinal))
        {
            AddAndStart(window);
        }
        else
        {
            window.KeyPressQwerty(PhysicalKey.Enter, string.Equals(how, "meta", StringComparison.Ordinal) ? RawInputModifiers.Meta : RawInputModifiers.Control);
        }

        await Until(window, () => _server.Woken.Count == 1);

        Assert.Equal((string.Empty, "owner"), (_server.Woken[0].Text, _server.Woken[0].Source));
        Assert.Equal("It says no twice.\n\nSee the log.", Assert.Single(_server.DetailSaves).Notes);
        Assert.Equal(_server.Woken[0].Card, hub.SelectedCard?.Id);
    });

    [Fact]
    public Task A_long_message_with_tabs_lives_in_the_notes() => OnBoard(async (window, hub) =>
    {
        var rest = "a\tb " + new string('x', 5_000);
        _ = Draft(window, hub, "Fix the gate\n" + rest);

        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        Assert.Equal(rest, _server.DetailSaves[0].Notes);
        Assert.Equal(string.Empty, _server.Woken[0].Text);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task A_pasted_key_puts_its_lines_under_the_notes_the_card_has(bool start) => OnBoard(async (window, hub) =>
    {
        _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2, Notes: "mine");
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        _ = Draft(window, hub, "AW-12\nplease look", column);

        if (start)
        {
            AddAndStart(window);
        }
        else
        {
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        }

        await Until(window, () => !column.IsAddingCard && _server.Woken.Count == (start ? 1 : 0));

        var added = Assert.Single(_server.AddedCards);
        Assert.Equal(("AW-12", true), (added.Title, added.TitleMayNameIssue));
        Assert.Equal("mine\n\nplease look", Assert.Single(_server.DetailSaves).Notes);
        Assert.All(_server.Woken, static w => Assert.Equal(Added, w.Text));
    });

    [Fact]
    public Task Lines_that_do_not_fit_under_the_notes_write_nothing_and_stay() => OnBoard(async (window, hub) =>
    {
        _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2, Notes: new string('m', 7_000));
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        var text = "AW-12\n" + new string('x', 2_000);
        var box = Draft(window, hub, text, column);

        AddAndStart(window);
        await Until(window, () => Line(window).Length > 0);

        Assert.Empty(_server.DetailSaves);
        Assert.Empty(_server.Woken);
        Assert.Equal((true, text), (column.IsAddingCard, box.Text));
        Assert.Contains("over 8,000", Line(window), StringComparison.Ordinal);
    });

    [Fact]
    public Task Notes_that_are_not_saved_start_nothing_and_the_next_press_adds_no_second_card() => OnBoard(async (window, hub) =>
    {
        _server.DetailsError = new Error("SND-BOARD-001", ErrorKind.Conflict, "busy");
        var column = hub.Columns[0];
        var box = Draft(window, hub, Message);

        AddAndStart(window);
        await Until(window, () => Line(window).Length > 0);
        await hub.Refresh(_url, Token);
        Settle(window);

        Assert.Empty(_server.Woken);
        Assert.Equal((true, Message), (column.IsAddingCard, box.Text));
        Assert.StartsWith("Couldn't add the notes.", Line(window), StringComparison.Ordinal);
        Assert.EndsWith("Nothing was started.", Line(window), StringComparison.Ordinal);

        _server.DetailsError = null;
        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        _ = Assert.Single(_server.AddedCards);
        Assert.Equal((false, string.Empty), (column.IsAddingCard, Line(window)));
    });

    [Fact]
    public Task A_newer_board_read_in_flight_does_not_lose_the_start() => OnBoard(async (window, hub) =>
    {
        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        _server.HoldBoardCall("list", first.Task);
        var listed = Lists();
        _ = Draft(window, hub, Message);
        AddAndStart(window);
        await Until(window, () => Lists() > listed);
        _server.HoldBoardCall("list", second.Task);
        var newer = hub.Refresh(_url, Token);

        first.SetResult();
        await Until(window, () => _server.Woken.Count == 1);
        second.SetResult();
        await newer;

        int Lists() => _server.BoardCallLog.Count(static c => string.Equals(c, "list", StringComparison.Ordinal));
    });

    // a linked session may be running or long ended, and the server tells them apart: it types to the one and resumes the other
    [Theory]
    [InlineData(0, "started")]
    [InlineData(1, "resumed")]
    [InlineData(1, "queued")]
    public Task A_card_that_is_there_gets_one_wake_that_says_to_read_the_notes(int sessions, string outcome) => OnBoard(
        async (window, hub) =>
        {
            _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2);
            _server.Wake = body => Task.FromResult<Result<CardWakeResult>>(new CardWakeResult(body.RequestId, outcome, "claude-code/snd-1"));
            var column = hub.Columns.First(static c => c.Cards.Count > 0);
            _ = Draft(window, hub, "AW-12\nplease look", column);

            AddAndStart(window);
            await Until(window, () => _server.Woken.Count == 1 && hub.SelectedCard is { CanStart: true });

            Assert.Equal("please look", Assert.Single(_server.DetailSaves).Notes);
            Assert.Equal(Added, Assert.Single(_server.Woken).Text);
        },
        BoardSamples.Card("crd_1", "To Do", "Plan the route", sessions: sessions));

    [Fact]
    public Task A_key_with_no_new_lines_starts_the_card_with_no_text() => OnBoard(async (window, hub) =>
    {
        _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2);
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        _ = Draft(window, hub, "AW-12", column);

        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        Assert.Equal(string.Empty, _server.Woken[0].Text);
    });

    [Fact]
    public Task A_refused_wake_says_why_and_nothing_is_sent_later() => OnBoard(async (window, hub) =>
    {
        _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2);
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("SND-WAKE-021", ErrorKind.Conflict, "the seat is taken"));
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        _ = Draft(window, hub, "AW-12\nplease look", column);

        AddAndStart(window);
        await Until(window, () => hub.SelectedCard is { CanStart: true, HasNote: true });
        await hub.Refresh(_url, Token);
        Settle(window);

        Assert.Contains("The seat is taken", hub.SelectedCard!.NoteText, StringComparison.Ordinal);
        _ = Assert.Single(_server.Woken);
    });

    [Fact]
    public Task A_long_first_line_is_cut_at_a_word_and_stays_whole_in_the_notes() => OnBoard(async (window, hub) =>
    {
        var line = string.Join(' ', Enumerable.Repeat("gate", 80));
        _ = Draft(window, hub, line);

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Until(window, () => _server.DetailSaves.Count == 1);

        var title = Assert.Single(_server.AddedCards).Title;
        Assert.InRange(title.Length, 200, 300);
        Assert.EndsWith(" gate", title, StringComparison.Ordinal);
        Assert.Equal(line, _server.DetailSaves[0].Notes);
    });

    [Fact]
    public Task A_message_too_long_for_the_notes_adds_nothing_and_stays() => OnBoard((window, hub) =>
    {
        var text = "Fix the gate\n" + new string('x', 9_000);
        var box = Draft(window, hub, text);

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle(window);

        Assert.Empty(_server.AddedCards);
        Assert.Equal(text, box.Text);
        Assert.Contains("8,000", Line(window), StringComparison.Ordinal);
        return Task.CompletedTask;
    });

    private static TextBox Draft(Window window, BoardHubViewModel hub, string text, BoardColumnViewModel? column = null)
    {
        var into = column ?? hub.Columns[0];
        into.BeginAddCard();
        Settle(window);
        var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsEffectivelyVisible && ReferenceEquals(b.DataContext, into));
        box.Text = text;
        _ = box.Focus();
        Settle(window);
        return box;
    }

    // what the column says under its add box
    private static string Line(Window window) =>
        string.Concat(window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && string.Equals(t.Name, "BoardAddCardProblem", StringComparison.Ordinal)).Select(static t => t.Text));

    private static void AddAndStart(Window window) =>
        window.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Add and start", StringComparison.Ordinal))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body, BoardCardView? card = null) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardAddCardTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(BoardSamples.Board([card ?? BoardSamples.Card("crd_1", "To Do", "Plan the route")], [], leftBehind: 0, BoardSamples.Github));
            using var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher(), clock: new FakeTimeProvider(BoardSamples.Noon));
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1400, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                await body(window, hub);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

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
}
