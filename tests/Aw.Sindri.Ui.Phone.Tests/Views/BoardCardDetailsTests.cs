using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A card's priority, due date, labels and notes on the phone, to read (issue 6105). An overdue date says so in words, and many labels stay few on the screen.</summary>
[Trait("Lane", "integration")]
public sealed class BoardCardDetailsTests : IDisposable
{
    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly BoardsViewModel _tab;

    public BoardCardDetailsTests()
    {
        _http = new HttpClient(_sindri);
        // why: 02:00 UTC is still the day before five hours west of it, so "today" is the phone's day and not UTC's
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 3, 10, 2, 0, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("west", TimeSpan.FromHours(-5), "west", "west"));
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        _tab = new BoardsViewModel(api, static () => RemoteSindri.Address(5000), doors: null, clock);
        _sindri.On("GET /sindri/boards", """{"boards":[{"id":"brd_1","name":"Sprint"}]}""");
    }

    public void Dispose() => _http.Dispose();

    [Theory]
    [InlineData("To Do", ""","priority":"High" """, "high priority")]
    [InlineData("To Do", ""","due":"2099-01-01" """, "Due 2099-01-01")]
    [InlineData("To Do", ""","due":"Friday" """, "Due Friday")]
    [InlineData("To Do", ""","due":"2000-01-01" """, "Overdue: 2000-01-01")]
    [InlineData("To Do", ""","due":"yesterday" """, "Overdue: yesterday")]
    [InlineData("To Do", ""","due":"overdue since May" """, "overdue since May")]
    [InlineData("Done", ""","due":"2000-01-01" """, "Due 2000-01-01")]
    [InlineData("To Do", ""","labels":"api, , ops" """, "api")]
    [InlineData("To Do", ""","due":"2026-03-09" """, "Due 2026-03-09")]
    [InlineData("To Do", ""","due":"2026-03-08" """, "Overdue: 2026-03-08")]
    [InlineData("To Do", ""","due":"due Friday" """, "due Friday")]
    [InlineData("To Do", ""","priority":"High priority" """, "high priority")]
    [InlineData("To Do", ""","due":"due yesterday" """, "Overdue: yesterday")]
    [InlineData("To Do", ""","handsOff":true """, "Hands-off")]
    [InlineData("Done", ""","handsOff":true """, "Hands-off")]
    [InlineData("To Do", ""","due":"Due: yesterday" """, "Overdue: yesterday")]
    [InlineData("To Do", ""","due":"due 2000-01-01" """, "Overdue: 2000-01-01")]
    [InlineData("To Do", ""","due":"due 2099-01-01" """, "due 2099-01-01")]
    [InlineData("Done", ""","due":"due 2000-01-01" """, "due 2000-01-01")]
    public Task The_card_says_what_was_saved_on_it(string column, string fields, string said) => OnUi(async () =>
    {
        Card(column, fields);

        var window = await Open();

        Assert.Contains(said, Chips(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Many_and_long_labels_stay_few_and_short() => OnUi(async () =>
    {
        var labels = string.Join(',', Enumerable.Range(1, 30).Select(static i => new string('a', 80) + i));
        Card("To Do", $""","labels":"{labels}" """);

        var window = await Open();

        var chips = Chips(window).ToList();
        Assert.Equal(4, chips.Count);
        Assert.Equal("+27 more", chips[^1]);
        Assert.All(chips, static c => Assert.True(c.Length <= 30, c));
        window.Close();
    });

    [Theory]
    [InlineData(""","priority":"None","due":"","labels":"" """)]
    [InlineData(""","priority":"No priority" """)]
    [InlineData(""","priority":"priority: none" """)]
    public Task No_priority_and_nothing_saved_add_no_chip(string fields) => OnUi(async () =>
    {
        Card("To Do", fields);

        var window = await Open();

        Assert.Empty(Chips(window));
        window.Close();
    });

    [Theory]
    [InlineData(""","priority":"High","due":"2000-01-01","labels":"api, ops" """, "high priority \u00B7 Overdue: 2000-01-01")]
    [InlineData(""","priority":"High","due":"2099-01-01","labels":"a, b, c, d" """, "high priority")]
    [InlineData(""","priority":"High","handsOff":true """, "Hands-off \u00B7 high priority")]
    public Task The_list_row_keeps_only_the_hands_off_mark_the_priority_and_an_overdue_date(string fields, string row) => OnUi(async () =>
    {
        Card("To Do", fields);

        await _tab.Load();

        Assert.Equal(row, ((IListed)_tab.Cards[0]).Summary);
    });

    [Fact]
    public Task The_list_row_of_a_done_card_leaves_out_a_date_that_says_overdue() => OnUi(async () =>
    {
        Card("Done", ""","priority":"High","due":"overdue since May" """);

        await _tab.Load();

        Assert.Equal("high priority", ((IListed)_tab.Cards[0]).Summary);
    });

    [Fact]
    public Task The_list_row_of_a_done_card_leaves_out_the_hands_off_mark() => OnUi(async () =>
    {
        Card("Done", ""","priority":"High","handsOff":true """);

        await _tab.Load();

        Assert.Equal("high priority", ((IListed)_tab.Cards[0]).Summary);
    });

    [Theory]
    [InlineData("High priority", "warning")]
    [InlineData("Urgent Priority", "error")]
    [InlineData("priority: high", "warning")]
    [InlineData("High-priority", "warning")]
    [InlineData("priority: urgent", "error")]
    public Task A_priority_saved_with_the_word_keeps_its_colour(string saved, string colour) => OnUi(async () =>
    {
        Card("To Do", $""","priority":"{saved}" """);

        var window = await Open();

        var chip = Assert.Single(window.GetVisualDescendants().OfType<Border>(), static b => b.IsEffectivelyVisible && b.Classes.Contains("chip"));
        Assert.Contains(colour, chip.Classes, StringComparer.Ordinal);
        window.Close();
    });

    [Theory]
    [InlineData("not high priority")]
    [InlineData("highway")]
    [InlineData("low, was high priority")]
    public Task Words_that_only_hold_high_get_no_colour(string saved) => OnUi(async () =>
    {
        Card("To Do", $""","priority":"{saved}" """);

        var window = await Open();

        var chip = Assert.Single(window.GetVisualDescendants().OfType<Border>(), static b => b.IsEffectivelyVisible && b.Classes.Contains("chip"));
        Assert.DoesNotContain("warning", chip.Classes, StringComparer.Ordinal);
        Assert.DoesNotContain("error", chip.Classes, StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_label_cut_at_an_emoji_keeps_the_emoji_whole() => OnUi(async () =>
    {
        const string Family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";
        var start = new string('a', 28) + Family;
        Card("To Do", $""","labels":"{start}bbb" """);

        var window = await Open();

        Assert.Equal([start + "\u2026"], Chips(window), StringComparer.Ordinal);
        window.Close();
    });

    [Theory]
    [InlineData("To Do", true)]
    [InlineData("Done", false)]
    public Task Urgent_and_overdue_are_red_and_not_on_a_done_card(string column, bool red) => OnUi(async () =>
    {
        Card(column, ""","priority":"Urgent","due":"2000-01-01" """);

        var window = await Open();

        var chips = window.GetVisualDescendants().OfType<Border>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("chip")).ToList();
        Assert.Equal(2, chips.Count);
        Assert.All(chips, chip => Assert.Equal(red, chip.Classes.Contains("error")));
        Assert.DoesNotContain(chips, static c => c.Classes.Contains("warning"));
        window.Close();
    });

    [Theory]
    [InlineData("To Do", true)]
    [InlineData("Done", false)]
    public Task Hands_off_is_orange_and_not_on_a_done_card(string column, bool orange) => OnUi(async () =>
    {
        Card(column, ""","handsOff":true """);

        var window = await Open();

        var chip = Assert.Single(window.GetVisualDescendants().OfType<Border>(), static b => b.IsEffectivelyVisible && b.Classes.Contains("chip"));
        Assert.Equal(orange, chip.Classes.Contains("warning"));
        window.Close();
    });

    [Fact]
    public Task The_saved_notes_are_there_to_read_line_by_line() => OnUi(async () =>
    {
        Card("To Do", ""","notes":"Keep the old column.\nAsk the report team first." """);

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
        Card("To Do", fields);

        var window = await Open();

        Assert.DoesNotContain("Notes", Texts(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task Notes_changed_on_the_computer_show_at_the_next_read() => OnUi(async () =>
    {
        Card("To Do", ""","notes":"Before" """);
        var window = await Open();

        Card("To Do", ""","notes":"After" """);
        await _tab.Load();
        Dispatcher.UIThread.RunJobs();

        var texts = Texts(window);
        Assert.Contains("After", texts, StringComparer.Ordinal);
        Assert.DoesNotContain("Before", texts, StringComparer.Ordinal);
        window.Close();
    });

    private static List<string> Texts(Window window) => [.. window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text ?? string.Empty)];

    private static IEnumerable<string> Chips(Window window) => window.GetVisualDescendants().OfType<Border>()
        .Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("chip"))
        .Select(static b => ((TextBlock)b.Child!).Text ?? string.Empty);

    private static Task OnUi(Func<Task> test) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardDetailsTests).Assembly).Dispatch(
        async () =>
        {
            await test();
            return true;
        },
        TestContext.Current.CancellationToken);

    private void Card(string column, string fields) => _sindri.On(
        "GET /sindri/boards/brd_1",
        $$$"""{"boards":null,"board":{"board":{"id":"brd_1","name":"Sprint","columns":["{{{column}}}"]},"cards":[{"card":{"id":"card_1","column":"{{{column}}}","title":"Export","version":1{{{fields}}}}}],"prOnly":[],"leftBehind":0}}""");

    // the open phone, where the first card shows beside the list
    private async Task<Window> Open()
    {
        await _tab.Load();
        var window = new Window { Width = 866, Height = 669, Content = new BoardsView { DataContext = _tab } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }
}
