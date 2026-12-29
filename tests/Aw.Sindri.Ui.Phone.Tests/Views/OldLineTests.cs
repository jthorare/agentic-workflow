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

/// <summary>"Last read ..." shows on every return to the app and goes with the next good read, so it moves nothing a finger is on: closed Duo, largest text.</summary>
[Trait("Lane", "integration")]
public sealed class OldLineTests
{
    private const double Largest = 53d / 17;

    [Fact]
    public Task The_first_card_on_Needs_You_stays_where_it_is() => OnUi(static async () =>
    {
        var sindri = new CannedSindri();
        using var http = new HttpClient(sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), clock);
        Waits.Decisions(sindri, risky: false, "DEC-1", "DEC-2");
        await tab.Load();

        StaysPut(new NeedsYouView { DataContext = tab }, tab, "Title of DEC-1");
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_card_on_Boards_stays_where_it_is(bool onItsPage) => OnUi(async () =>
    {
        const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress"],"autoMove":false}""";
        const string Card = """{"card":{"id":"card_1","column":"In Progress","title":"Retry the export","version":1}}""";
        var sindri = new CannedSindri();
        sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{{{Card}}}],"prOnly":[],"leftBehind":0}}""");
        using var http = new HttpClient(sindri);
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        var tab = new BoardsViewModel(api, static () => RemoteSindri.Address(5000), clock: clock);
        await tab.Load();
        if (onItsPage)
        {
            tab.Panes.Pick("card_1");
            await tab.Reading;
        }

        StaysPut(new BoardsView { DataContext = tab }, tab, "Retry the export");
    });

    private static void StaysPut(Control view, IPhoneTab tab, string title)
    {
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var before = Top(window, title);

        tab.LinkLost();
        Dispatcher.UIThread.RunJobs();

        var old = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && t.Text?.StartsWith("Last read ", StringComparison.Ordinal) == true);
        var area = new Rect(old.TranslatePoint(default, window)!.Value, old.Bounds.Size);
        Assert.True(area.Top >= 0 && area.Bottom <= 678.5, $"the line is at {area}");
        Assert.Equal(before, Top(window, title), 2);
        window.Close();
    }

    private static double Top(Window window, string title) => window.GetVisualDescendants().OfType<TextBlock>()
        .First(t => t.IsEffectivelyVisible && string.Equals(t.Text, title, StringComparison.Ordinal))
        .TranslatePoint(default, window)!.Value.Y;

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(OldLineTests).Assembly).Dispatch(
        async () =>
        {
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, Largest);
            try
            {
                await body();
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }

            return true;
        },
        TestContext.Current.CancellationToken);
}
