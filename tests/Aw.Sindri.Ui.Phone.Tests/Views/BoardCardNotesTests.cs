using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Long notes of a card on the phone show their start until a tap, as a long message of the chat does (issue 6105). Their https links open.</summary>
[Trait("Lane", "integration")]
public sealed class BoardCardNotesTests : IDisposable
{
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do"],"autoMove":false}""";
    private const string Line = "Check the reader.";

    // 5,400 characters once read, far past what shows at first
    private static readonly string _long = string.Concat(Enumerable.Repeat(Line + "\\n", 300)) + "Last line";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly BoardsViewModel _tab;

    public BoardCardNotesTests()
    {
        _http = new HttpClient(_sindri);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero));
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        _tab = new BoardsViewModel(api, static () => RemoteSindri.Address(5000), doors: null, clock);
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On("GET /sindri/board-cards/card_1", """{"card":{"version":1},"replies":[],"reply":{"availability":"unavailable","reason":"none"}}""");
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public Task The_saved_notes_are_there_to_read_line_by_line() => OnUi(async () =>
    {
        CardFields(""","notes":"Keep the old column.\nAsk the report team first." """);

        var window = await Open();

        var texts = Texts(window);
        Assert.Contains("Notes", texts, StringComparer.Ordinal);
        Assert.Contains("Keep the old column.\nAsk the report team first.", texts, StringComparer.Ordinal);
        window.Close();
    });

    [Theory]
    [InlineData("")]
    [InlineData(""","notes":"" """)]
    [InlineData(""","notes":" \n\u200b " """)]
    public Task No_saved_notes_add_nothing(string fields) => OnUi(async () =>
    {
        CardFields(fields);

        var window = await Open();

        Assert.DoesNotContain("Notes", Texts(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Notes_changed_on_the_computer_show_at_the_next_read() => OnUi(async () =>
    {
        CardFields(""","notes":"Before" """);
        var window = await Open();

        CardFields(""","notes":"After" """);
        await _tab.Load();
        Dispatcher.UIThread.RunJobs();

        var texts = Texts(window);
        Assert.Contains("After", texts, StringComparer.Ordinal);
        Assert.DoesNotContain("Before", texts, StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Long_notes_show_their_start_until_a_tap() => OnUi(async () =>
    {
        Card(_long);
        var window = await Open();
        Assert.Equal(2001, Notes(window).Length);
        var more = Assert.Single(ShowAll(window));
        Assert.Equal("Show all, notes", AutomationProperties.GetName(more));

        Tap(window, more);

        Assert.EndsWith("Last line", Notes(window), StringComparison.Ordinal);
        Assert.Empty(ShowAll(window));
        window.Close();
    });

    [Fact]
    public Task Notes_of_two_thousand_characters_show_whole() => OnUi(async () =>
    {
        var notes = new string('a', 2000);
        Card(notes);

        var window = await Open();

        Assert.Contains(notes, Texts(window), StringComparer.Ordinal);
        Assert.Empty(ShowAll(window));
        window.Close();
    });

    [Fact]
    public Task The_start_never_ends_in_half_a_character() => OnUi(async () =>
    {
        var start = new string('a', 1999);
        Card(start + "\U0001F600" + new string('b', 100));

        var window = await Open();

        Assert.Contains(start + "\u2026", Texts(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Opening_the_rest_keeps_the_reader_at_the_same_place() => OnUi(async () =>
    {
        Card(_long);
        var window = await Open();
        var more = Assert.Single(ShowAll(window));
        more.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var before = Top(window);
        Assert.True(before < 0, "the page is scrolled to the end of the start");

        Tap(window, more);

        Assert.EndsWith("Last line", Notes(window), StringComparison.Ordinal);
        Assert.Equal(before, Top(window), 1.0);
        window.Close();
    });

    [Fact]
    public Task Opened_notes_stay_open_at_the_next_reads() => OnUi(async () =>
    {
        Card(_long);
        var window = await Open();
        Tap(window, Assert.Single(ShowAll(window)));

        await _tab.Load();
        Card(_long + " changed");
        await _tab.Load();
        Dispatcher.UIThread.RunJobs();

        Assert.EndsWith("Last line changed", Notes(window), StringComparison.Ordinal);
        Assert.Empty(ShowAll(window));
        window.Close();
    });

    [Fact]
    public Task Only_https_addresses_in_the_notes_have_a_button() => OnUi(async () =>
    {
        // why: the second address stands past the start, and the chat offers such a one too
        Card("See http://plain.example, http://localhost:5000, file:///report and https://example.com/runbook\\n" + _long + " https://docs.example.org/x");

        var window = await Open();

        var links = Buttons(window).Select(AutomationProperties.GetName).Where(static n => n?.StartsWith("Open ", StringComparison.Ordinal) == true);
        Assert.Equal(["Open example.com, https://example.com/runbook", "Open docs.example.org, https://docs.example.org/x"], links, StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_failed_note_link_offers_a_copy_until_the_address_changes() => OnUi(async () =>
    {
        Card("See https://example.com/runbook");
        var window = await Open();
        var card = Assert.Single(_tab.Cards);
        var address = Assert.Single(card.NoteLinks).Address;

        await card.NoteLink.Open(address, static (_, _) => Task.FromResult(false));
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(CardLabels.CopyLink, Texts(window), StringComparer.Ordinal);
        Assert.Equal(address, card.NoteLink.Address);
        Assert.Null(card.Link.Unopened);

        Card("See https://example.com/new");
        await _tab.Load();
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(CardLabels.CopyLink, Texts(window), StringComparer.Ordinal);
        Assert.Null(card.NoteLink.Address);
        window.Close();
    });

    [Fact]
    public Task A_link_taken_out_of_the_notes_loses_its_button() => OnUi(async () =>
    {
        Card("See https://example.com/runbook");
        var window = await Open();

        Card("Nothing to open");
        await _tab.Load();
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain(Buttons(window), static b => AutomationProperties.GetName(b)?.StartsWith("Open ", StringComparison.Ordinal) == true);
        window.Close();
    });

    private static IEnumerable<Button> Buttons(Window window) => window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible);

    private static List<Button> ShowAll(Window window) => [.. Buttons(window).Where(static b => string.Equals(b.Content as string, "Show all", StringComparison.Ordinal))];

    private static List<string> Texts(Window window) => [.. window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text ?? string.Empty)];

    private static TextBlock Block(Window window) => window.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.IsEffectivelyVisible && t.Text?.StartsWith(Line, StringComparison.Ordinal) == true);

    private static string Notes(Window window) => Block(window).Text ?? string.Empty;

    private static double Top(Window window) => Block(window).TranslatePoint(default, window)?.Y ?? double.NaN;

    private static void Tap(Window window, Button button)
    {
        button.BringIntoView();
        Fingers.Draw(window);
        var middle = Fingers.Middle(window, button);
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Task<bool> OnUi(Func<Task> test) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardNotesTests).Assembly).Dispatch(
        async () =>
        {
            await test();
            return true;
        },
        TestContext.Current.CancellationToken);

    // notes come as they stand inside a JSON string
    private void Card(string notes) => CardFields($""","notes":"{notes}" """);

    private void CardFields(string fields) => _sindri.On(
        "GET /sindri/boards/brd_1",
        $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{"card":{"id":"card_1","column":"To Do","title":"Export","version":1{{{fields}}}}}],"prOnly":[],"leftBehind":0}}""");

    // the open phone, where the first card shows beside the list
    private async Task<Window> Open()
    {
        await _tab.Load();
        Assert.Null(_tab.Problem);
        _ = Assert.Single(_tab.Cards);
        var window = new Window { Width = 866, Height = 669, Content = new BoardsView { DataContext = _tab } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }
}
