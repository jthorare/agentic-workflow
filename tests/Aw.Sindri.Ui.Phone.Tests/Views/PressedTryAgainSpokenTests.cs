using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A person who presses "Try again" hears why it failed, also when the words are the ones that stood there. A read nobody asked for says nothing new.</summary>
[Trait("Lane", "integration")]
public sealed class PressedTryAgainSpokenTests : IDisposable
{
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress"],"autoMove":false}""";

    // why: a route with no answer drops the connection, so every read of this one fails
    private readonly CannedSindri _sindri = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly PhoneRig _rig = new();
    private readonly HttpClient _http;
    private readonly SindriApiClient _api;

    public PressedTryAgainSpokenTests()
    {
        _http = new HttpClient(_sindri);
        _api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
    }

    public void Dispose() => _http.Dispose();

    [Theory]
    [InlineData("Boards")]
    [InlineData("Needs You")]
    [InlineData("Usage")]
    public Task Each_press_that_fails_again_is_spoken(string tab) => OnUi(async () =>
    {
        var (page, load, problem) = Page(tab);
        var (window, _) = Show(page);
        await load();
        Dispatcher.UIThread.RunJobs();

        await Press(window);
        await Press(window);
        await load();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([(problem()!, true), (problem()!, true)], _rig.System.Announced);
        window.Close();
    });

    [Fact]
    public Task A_press_on_a_card_that_fails_again_is_spoken() => OnUi(async () =>
    {
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{"card":{"id":"card_1","column":"In Progress","title":"First","version":1}}],"prOnly":[],"leftBehind":0}}""");
        var tab = new BoardsViewModel(_api, Address, doors: null, _clock);
        await tab.Load();
        tab.Panes.Pick("card_1");
        await tab.Reading;
        var card = Assert.Single(tab.Cards);
        var (window, _) = Show(new CardView { DataContext = card });

        await Press(window);

        Assert.Equal([(card.Talk!.Status, true)], _rig.System.Announced);
        window.Close();
    });

    [Fact]
    public Task A_press_on_the_wall_is_spoken_while_it_fails_and_not_once_it_works() => OnUi(async () =>
    {
        var works = false;
        using var wall = Wall(() => Task.FromResult(works ? NoSessions() : Refused()));
        var (window, _) = Show(new PhoneWallView { DataContext = wall });
        wall.Show();
        await wall.Refresh(TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        var why = wall.Message;

        await Press(window);
        works = true;
        await Press(window);

        Assert.Equal([(why, true)], _rig.System.Announced);
        window.Close();
    });

    // why: the answer may come after the person went to another tab, or after the app locked
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task An_answer_that_nobody_can_see_is_not_spoken(bool locked) => OnUi(async () =>
    {
        TaskCompletionSource<Result<SessionList>>? held = null;
        using var wall = Wall(() => held?.Task ?? Task.FromResult(Refused()));
        var page = new PhoneWallView { DataContext = wall };
        var (window, view) = Show(page);
        wall.Show();
        await wall.Refresh(TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        held = new TaskCompletionSource<Result<SessionList>>();
        var again = Invoke(window);

        if (locked)
        {
            view.Cover.Content = new TextBlock();
        }
        else
        {
            page.IsVisible = false;
        }

        held.SetResult(Refused());
        await Ended(again);

        Assert.Empty(_rig.System.Announced);
        window.Close();
    });

    // why: a page that was taken off the app still calls itself visible
    [Fact]
    public Task An_answer_for_a_page_that_was_taken_away_is_not_spoken() => OnUi(async () =>
    {
        TaskCompletionSource<Result<SessionList>>? held = null;
        using var wall = Wall(() => held?.Task ?? Task.FromResult(Refused()));
        var (window, view) = Show(new PhoneWallView { DataContext = wall });
        wall.Show();
        await wall.Refresh(TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        held = new TaskCompletionSource<Result<SessionList>>();
        var again = Invoke(window);

        view.Slot.Content = new TextBlock();
        Dispatcher.UIThread.RunJobs();
        held.SetResult(Refused());
        await Ended(again);

        Assert.Empty(_rig.System.Announced);
        window.Close();
    });

    private static Uri Address() => RemoteSindri.Address(5000);

    private static Result<SessionList> Refused() => new Error("SND-CLI-001", ErrorKind.Unavailable, "not running");

    private static Result<SessionList> NoSessions() => new SessionList([], [], [], new SessionListCounts(0, 0, 0), Empty: null, DateTimeOffset.UnixEpoch);

    private PhoneWallViewModel Wall(Func<Task<Result<SessionList>>> read) => new(_ => read(), static _ => null!, _clock);

    private (Control View, Func<Task> Load, Func<string?> Problem) Page(string tab)
    {
        switch (tab)
        {
            case "Boards":
                var boards = new BoardsViewModel(_api, Address, doors: null, _clock);
                return (new BoardsView { DataContext = boards }, boards.Load, () => boards.Problem);
            case "Needs You":
                var needs = new NeedsYouViewModel(_api, Address, new FakeAppLock(), _clock);
                return (new NeedsYouView { DataContext = needs }, needs.Load, () => needs.Problem);
            default:
                var usage = new UsageViewModel(_api, Address, _clock);
                return (new UsageView { DataContext = usage }, usage.Load, () => usage.Problem);
        }
    }

    // the app's own view, unlocked, with the page in the place of its screen
    private (Window Window, PhoneView View) Show(Control page)
    {
        var view = new PhoneView { DataContext = _rig.App };
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        view.Cover.Content = null;
        view.Slot.Content = page;
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    // presses as VoiceOver does
    private static Button Invoke(Window window)
    {
        var again = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Try again", StringComparison.Ordinal));
        Assert.IsAssignableFrom<IInvokeProvider>(ControlAutomationPeer.CreatePeerForElement(again)).Invoke();
        return again;
    }

    private static Task Press(Window window) => Ended(Invoke(window));

    private static async Task Ended(Button pressed)
    {
        for (var i = 0; !pressed.Command!.CanExecute(parameter: null); i++)
        {
            Assert.True(i < 4000, "the read never ended");
            await Task.Delay(TimeSpan.FromMilliseconds(1), TimeProvider.System, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static Task OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(PressedTryAgainSpokenTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
