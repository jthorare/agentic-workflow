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

/// <summary>A card's priority, due date and labels on the phone, to read (issue 6105). An overdue date says so in words, and many labels stay few on the screen.</summary>
[Trait("Lane", "integration")]
public sealed class BoardCardDetailsTests : IDisposable
{
    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly BoardsViewModel _tab;

    public BoardCardDetailsTests()
    {
        _http = new HttpClient(_sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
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

    [Fact]
    public Task No_priority_and_nothing_saved_add_no_chip() => OnUi(async () =>
    {
        Card("To Do", ""","priority":"None","due":"","labels":"" """);

        var window = await Open();

        Assert.Empty(Chips(window));
        window.Close();
    });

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
