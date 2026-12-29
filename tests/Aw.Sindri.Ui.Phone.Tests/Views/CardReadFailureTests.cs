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

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A card whose replies couldn't be read can be read again by hand.</summary>
[Trait("Lane", "integration")]
public sealed class CardReadFailureTests : IDisposable
{
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress"],"autoMove":false}""";
    private const string Detail = "GET /sindri/board-cards/card_1";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly BoardsViewModel _tab;

    public CardReadFailureTests()
    {
        _http = new HttpClient(_sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        _tab = new BoardsViewModel(RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock), static () => RemoteSindri.Address(5000), doors: null, clock);
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{"card":{"id":"card_1","column":"In Progress","title":"First","version":1}}],"prOnly":[],"leftBehind":0}}""");
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public Task Try_again_shows_only_after_a_failed_read_and_reads_the_replies() => OnUi(async () =>
    {
        await _tab.Load();
        _tab.Panes.Pick("card_1");
        await _tab.Reading;
        var window = new Window { Width = 381, Height = 678, Content = new CardView { DataContext = Assert.Single(_tab.Cards) } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var again = Assert.Single(Buttons(window));

        _sindri.On(Detail, """{"card":{"version":1},"replies":[],"reply":{"availability":"ready","route":"terminal","target":"t1","lastMessage":"What next?"}}""");
        again.Command!.Execute(parameter: null);
        for (var i = 0; Buttons(window).Count > 0; i++)
        {
            Assert.True(i < 4000, "the failed read stayed");
            await Task.Delay(TimeSpan.FromMilliseconds(1), TimeProvider.System, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Contains("What next?", window.GetVisualDescendants().OfType<TextBlock>().Select(static t => t.Text), StringComparer.Ordinal);
        window.Close();
    });

    private static List<Button> Buttons(Window window) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Try again", StringComparison.Ordinal))];

    private static Task OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CardReadFailureTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
