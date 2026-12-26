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

/// <summary>One pasted message makes a card, and "Add and start" starts its agent with it (issue 6774, F23).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardAddCardTests
{
    private const string Message = "Fix the gate\r\nIt says no twice.\n\nSee the log.";
    private const string Sent = "Fix the gate\nIt says no twice.\n\nSee the log.";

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

    [Theory]
    [InlineData("button")]
    [InlineData("control")]
    [InlineData("meta")]
    public Task Add_and_start_starts_one_agent_with_the_message(string how) => OnBoard(async (window, hub) =>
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

        Assert.Equal((Sent, "owner"), (_server.Woken[0].Text, _server.Woken[0].Source));
        Assert.Equal(_server.Woken[0].Card, hub.SelectedCard?.Id);
    });

    [Fact]
    public Task A_ticket_key_keeps_the_notes_that_its_card_has() => OnBoard(async (window, hub) =>
    {
        _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2, Notes: "mine");
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        _ = Draft(window, hub, "AW-12\nplease look", column);

        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        var added = Assert.Single(_server.AddedCards);
        Assert.Equal(("AW-12", true), (added.Title, added.TitleMayNameIssue));
        Assert.Empty(_server.DetailSaves);
        Assert.Equal(("crd_1", "AW-12\nplease look"), (_server.Woken[0].Card, _server.Woken[0].Text));
    });

    [Fact]
    public Task A_failed_start_keeps_the_card_and_the_next_Start_sends_the_message() => OnBoard(async (window, hub) =>
    {
        _server.Wake = static _ => Task.FromResult<Result<CardWakeResult>>(new Error("SND-WAKE-017", ErrorKind.Conflict, "no repo"));
        _ = Draft(window, hub, Message);
        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1 && hub.SelectedCard is { CanStart: true });
        var card = hub.SelectedCard!;

        _server.Wake = static body => Task.FromResult<Result<CardWakeResult>>(new CardWakeResult(body.RequestId, "started", "claude-code/snd-2"));
        await card.Start(Token);
        await card.Start(Token);

        Assert.Equal([Sent, Sent, string.Empty], _server.Woken.Select(static w => w.Text), StringComparer.Ordinal);
    });

    [Fact]
    public Task A_message_over_the_wake_limit_points_the_agent_at_the_notes() => OnBoard(async (window, hub) =>
    {
        var rest = new string('x', 5_000);
        _ = Draft(window, hub, "Fix the gate\n" + rest);

        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        Assert.Equal(rest, _server.DetailSaves[0].Notes);
        Assert.Equal("Do what the notes of this card say.", _server.Woken[0].Text);
    });

    [Fact]
    public Task A_card_that_has_notes_keeps_a_message_too_long_to_send_in_the_box() => OnBoard(async (window, hub) =>
    {
        _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2, Notes: "mine");
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        var text = "AW-12\n" + new string('x', 5_000);
        var box = Draft(window, hub, text, column);

        AddAndStart(window);
        await Until(window, () => hub.FailedText.Length > 0);

        Assert.Empty(_server.Woken);
        Assert.Empty(_server.DetailSaves);
        Assert.Equal((true, text), (column.IsAddingCard, box.Text));
        Assert.Equal("That card has notes already, and the message is too long to send. Nothing was started.", hub.FailedText);
    });

    [Fact]
    public Task A_card_that_has_notes_keeps_the_lines_that_Enter_would_drop() => OnBoard(async (window, hub) =>
    {
        _server.AddedIs = new BoardCardRowView("crd_1", "To Do", "Plan the route", Version: 2, Notes: "mine");
        var column = hub.Columns.First(static c => c.Cards.Count > 0);
        var box = Draft(window, hub, "AW-12\nplease look", column);

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        await Until(window, () => hub.FailedText.Length > 0);

        Assert.Equal((true, "AW-12\nplease look"), (column.IsAddingCard, box.Text));
        Assert.Contains("has notes already", hub.FailedText, StringComparison.Ordinal);
    });

    [Fact]
    public Task Notes_that_are_not_saved_start_nothing_and_the_next_press_adds_no_second_card() => OnBoard(async (window, hub) =>
    {
        _server.DetailsError = new Error("SND-BOARD-001", ErrorKind.Conflict, "busy");
        var column = hub.Columns[0];
        var text = "Fix the gate\n" + new string('x', 5_000);
        var box = Draft(window, hub, text);

        AddAndStart(window);
        await Until(window, () => hub.FailedText.Length > 0);

        Assert.Empty(_server.Woken);
        Assert.Equal((true, text), (column.IsAddingCard, box.Text));
        Assert.StartsWith("Couldn't add the notes.", hub.FailedText, StringComparison.Ordinal);
        Assert.EndsWith("Nothing was started.", hub.FailedText, StringComparison.Ordinal);

        _server.DetailsError = null;
        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        _ = Assert.Single(_server.AddedCards);
        Assert.Equal("Do what the notes of this card say.", _server.Woken[0].Text);
        Assert.False(column.IsAddingCard);
    });

    [Fact]
    public Task Notes_that_are_not_saved_still_send_a_short_message_whole() => OnBoard(async (window, hub) =>
    {
        _server.DetailsError = new Error("SND-BOARD-001", ErrorKind.Conflict, "busy");
        _ = Draft(window, hub, Message);

        AddAndStart(window);
        await Until(window, () => _server.Woken.Count == 1);

        Assert.Equal(Sent, _server.Woken[0].Text);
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
        Assert.Contains("8,000", hub.FailedText, StringComparison.Ordinal);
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

    private static void AddAndStart(Window window) =>
        window.GetVisualDescendants().OfType<Button>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Add and start", StringComparison.Ordinal))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardAddCardTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "To Do", "Plan the route")], [], leftBehind: 0, BoardSamples.Github));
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
