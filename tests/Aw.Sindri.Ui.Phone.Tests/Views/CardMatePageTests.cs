using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The card's page with the card's own agent (M6): the box shows only where Sindri wakes one, and keeps its text over a fold.</summary>
[Trait("Lane", "integration")]
public sealed class CardMatePageTests : IDisposable
{
    private const double Closed = 381;
    private const double Open = 866;
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress"],"autoMove":false}""";
    private const string Cards = """{"card":{"id":"card_1","column":"In Progress","title":"First","version":1}}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly BoardsViewModel _tab;

    public CardMatePageTests()
    {
        _http = new HttpClient(_sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        _tab = new BoardsViewModel(RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock), static () => RemoteSindri.Address(5000), doors: null, clock);
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{{{Cards}}}],"prOnly":[],"leftBehind":0}}""");
    }

    public void Dispose() => _http.Dispose();

    [Theory]
    [InlineData(Closed, 1)]
    [InlineData(Closed, 1.5)]
    [InlineData(Open, 1)]
    [InlineData(Open, 1.5)]
    public Task A_card_whose_agent_Sindri_wakes_has_a_box_inside_the_page(double width, double text) => OnUi(async () =>
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat()));
            var window = await Opened(width);

            var box = Assert.Single(Shown<TextBox>(window));
            var send = Assert.Single(Shown<Button>(window), static b => string.Equals(b.Content as string, "Send", StringComparison.Ordinal));
            Assert.True(send.Bounds.Height >= 44);
            Assert.InRange(send.TranslatePoint(default, window)!.Value.X + send.Bounds.Width, 0, width);
            Assert.InRange(box.TranslatePoint(default, window)!.Value.X, 0, width);
            var status = Assert.Single(Shown<TextBlock>(window), static t => string.Equals(t.Text, "No agent is running. Sindri wakes the card's agent with what you send.", StringComparison.Ordinal));
            Assert.Equal(TextWrapping.Wrap, status.TextWrapping);
            Assert.InRange(status.TranslatePoint(default, window)!.Value.X + status.Bounds.Width, 0, width);
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    [Theory]
    [InlineData(Closed, Open)]
    [InlineData(Open, Closed)]
    public Task Text_stays_in_the_box_over_a_fold(double from, double to) => OnUi(async () =>
    {
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, SeatJson.Seat()));
        var window = await Opened(from);
        Assert.Single(Shown<TextBox>(window)).Text = "fix the red check";

        window.Width = to;
        Dispatcher.UIThread.RunJobs();
        await _tab.Reading;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("fix the red check", Assert.Single(Shown<TextBox>(window)).Text);
        Assert.DoesNotContain(_sindri.Calls, static c => c.StartsWith("POST", StringComparison.Ordinal));
        window.Close();
    });

    // The first is a Sindri from before the seat. The second names the wake call as not built.
    [Theory]
    [InlineData(null)]
    [InlineData("""{"generation":0,"occupant":"none","state":"none","route":"none","resumable":false,"queued":0,"waiting":[],"refusal":{"code":"SND-WAKE-099","detail":"Waking a card's agent is not built yet","fix":"x"}}""")]
    public Task A_card_whose_agent_Sindri_cannot_wake_has_no_box_and_no_button(string? agent) => OnUi(async () =>
    {
        _sindri.On(SeatJson.Detail, SeatJson.Card(SeatJson.NoAgent, agent));
        var window = await Opened(Closed);

        Assert.Empty(Shown<TextBox>(window));
        Assert.DoesNotContain("Send", Shown<Button>(window).Select(static b => b.Content));
        Assert.DoesNotContain("Take back", Shown<Button>(window).Select(static b => b.Content));
        Assert.Contains("No agent of this card is running.", Shown<TextBlock>(window).Select(static t => t.Text), StringComparer.Ordinal);
        window.Close();
    });

    private static List<T> Shown<T>(Window window)
        where T : Control => [.. window.GetVisualDescendants().OfType<T>().Where(static c => c.IsEffectivelyVisible)];

    private async Task<Window> Opened(double width)
    {
        await _tab.Load();
        var window = new Window { Width = width, Height = 669, Content = new BoardsView { DataContext = _tab } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var row = Assert.Single(Shown<Button>(window), static b => b.Classes.Contains("row"));
        row.Command!.Execute(row.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        await _tab.Reading;
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CardMatePageTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
