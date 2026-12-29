using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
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

/// <summary>A card's own page on the closed Duo, at the largest text, when the board can't be read again.</summary>
[Trait("Lane", "integration")]
public sealed class CardPageOldBoardTests
{
    private const double Largest = 53d / 17;

    [Fact]
    public Task A_dropped_board_read_shows_the_time_and_Try_again_on_the_card_page() => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(CardPageOldBoardTests).Assembly).Dispatch(
        static async () =>
        {
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, Largest);
            try
            {
                await Check();
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }

            return true;
        },
        TestContext.Current.CancellationToken);

    private static async Task Check()
    {
        const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress"],"autoMove":false}""";
        const string Card = """{"card":{"id":"card_1","column":"In Progress","title":"Retry the order export when the bucket is slow","version":1}}""";
        using var sindri = new CannedSindri();
        sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{{{Card}}}],"prOnly":[],"leftBehind":0}}""");
        using var http = new HttpClient(sindri);
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = ComputerId.Create("studio").Value;
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var tab = new BoardsViewModel(RemoteSindri.Client(http, secrets, computer, clock), static () => RemoteSindri.Address(5000), clock: clock);
        await tab.Load();
        tab.Panes.Pick("card_1");
        await tab.Reading;
        var window = new Window { Width = 381, Height = 678, Content = new BoardsView { DataContext = tab } };
        window.Show();

        sindri.Drop("GET /sindri/boards/brd_1");
        await tab.Load();
        Dispatcher.UIThread.RunJobs();

        Assert.True(tab.Panes.IsPage);
        var old = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && t.Text?.StartsWith("Last read ", StringComparison.Ordinal) == true);
        var again = Assert.Single(window.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && ReferenceEquals(b.Command, tab.Reload));
        foreach (var control in new Control[] { old, again })
        {
            control.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            var area = new Rect(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);
            Assert.True(area.Left >= 0 && area.Right <= 381.5 && area.Top >= 0 && area.Bottom <= 678.5, $"it is at {area}");
        }

        window.Close();
    }
}
