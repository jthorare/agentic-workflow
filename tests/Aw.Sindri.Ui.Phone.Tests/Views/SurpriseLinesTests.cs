using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Start;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A line that comes or goes by itself moves no row or button under a finger: closed Duo, normal and largest text.</summary>
[Trait("Lane", "integration")]
public sealed class SurpriseLinesTests
{
    private const double Largest = 53d / 17;
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress"],"autoMove":false}""";
    private const string Card = """{"card":{"id":"card_1","column":"In Progress","title":"Retry the export","version":1}}""";

    [Theory]
    [InlineData(1d, false)]
    [InlineData(1d, true)]
    [InlineData(Largest, false)]
    [InlineData(Largest, true)]
    public Task A_failed_read_of_Boards_moves_no_card(double text, bool onItsPage) => OnUi(text, async () =>
    {
        var sindri = Board(github: string.Empty);
        using var http = new HttpClient(sindri);
        var tab = Boards(http);
        await tab.Load();
        if (onItsPage)
        {
            tab.Panes.Pick("card_1");
            await tab.Reading;
        }

        var window = Show(new BoardsView { DataContext = tab });
        var before = Top(window, "Retry the export");

        sindri.Drop("GET /sindri/boards");
        await tab.Load();
        Dispatcher.UIThread.RunJobs();

        var again = Assert.Single(window.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && b.Content is "Try again");
        Assert.True(again.TranslatePoint(default, window)!.Value.Y > before, "Try again stands under the card's title");
        Assert.Equal(before, Top(window, "Retry the export"), 2);

        sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        await tab.Load();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(before, Top(window, "Retry the export"), 2);
        window.Close();
    });

    [Theory]
    [InlineData(1d)]
    [InlineData(Largest)]
    public Task A_stale_GitHub_source_moves_no_card(double text) => OnUi(text, async () =>
    {
        var sindri = Board(github: string.Empty);
        using var http = new HttpClient(sindri);
        var tab = Boards(http);
        await tab.Load();
        var window = Show(new BoardsView { DataContext = tab });
        var before = Top(window, "Retry the export");

        sindri.On("GET /sindri/boards/brd_1", BoardAnswer(""","github":{"source":"github","usable":false,"lastCode":"SND-X-001"}"""));
        await tab.Load();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(tab.SourceText);
        Assert.Equal(before, Top(window, "Retry the export"), 2);
        window.Close();
    });

    [Theory]
    [InlineData(1d)]
    [InlineData(Largest)]
    public Task A_failed_read_of_the_wall_moves_no_pane(double text) => OnUi(text, async () =>
    {
        var fails = false;
        var terminals = new FakeTerminals();
        _ = terminals.Add();
        SessionRowView[] sessions = [Session("sample-api")];
        using var wall = new PhoneWallViewModel(
            _ => Task.FromResult<Result<SessionList>>(fails
                ? new Error("SND-X-001", ErrorKind.Unavailable, "no answer")
                : new SessionList(sessions, [], [], new SessionListCounts(1, 0, 0), Empty: null, DateTimeOffset.UnixEpoch)),
            target => new PhoneTerminal(terminals, static () => RemoteSindri.Address(5000), target));
        var window = Show(new PhoneWallView { DataContext = wall });
        wall.Show();
        await wall.Refresh(TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();
        var before = Top(window, "sample-api", last: true);

        fails = true;
        await wall.Refresh(TestContext.Current.CancellationToken);
        Dispatcher.UIThread.RunJobs();

        Assert.True(wall.CanRetry);
        Assert.Equal(before, Top(window, "sample-api", last: true), 2);
        window.Close();
    });

    [Theory]
    [InlineData(1d)]
    [InlineData(Largest)]
    public Task A_lost_link_moves_nothing_on_the_start_form(double text) => OnUi(text, () =>
    {
        var home = Assert.IsType<HomeViewModel>(PhoneFixtures.Make("9-start"));
        var view = new PhoneView();
        view.Slot.Content = home;
        var window = Show(view);
        var form = Assert.IsType<StartViewModel>(home.Sheet!.Model);
        var box = view.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible);
        var before = box.TranslatePoint(default, window)!.Value.Y;

        ((IPhoneTab)form).LinkLost();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(form.NoForm);
        Assert.Equal(before, box.TranslatePoint(default, window)!.Value.Y, 2);
        window.Close();
        return Task.CompletedTask;
    });

    // why: the failed-read card and "Last read ..." are taller than the closed Duo's page leaves at the largest text
    [Fact]
    public Task At_the_largest_text_a_failed_read_leaves_the_cards_room_and_Try_again_in_reach() => OnUi(Largest, async () =>
    {
        var sindri = Board(github: string.Empty);
        using var http = new HttpClient(sindri);
        var tab = Boards(http);
        await tab.Load();
        var home = new HomeViewModel(PhoneRig.Studio, static () => Task.CompletedTask, static () => { }, _ => [new PhonePage("Boards", tab, static () => new BoardsView())]);
        home.Follow(LinkState.Connected(7415));   // before the view: a link that returns under a view holds its touches for a moment
        var view = new PhoneView();
        view.Slot.Content = home;
        var window = Show(view);

        sindri.Drop("GET /sindri/boards");
        await tab.Load();
        Dispatcher.UIThread.RunJobs();

        var page = Assert.Single(window.GetVisualDescendants().OfType<BoardsView>());
        var list = Assert.Single(page.GetVisualDescendants().OfType<PickList>()).FindAncestorOfType<ScrollViewer>()!;
        Assert.True(list.Viewport.Height >= 131.5, string.Create(CultureInfo.InvariantCulture, $"the cards have {list.Viewport.Height} of room"));
        var words = Assert.Single(page.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && string.Equals(t.Text, tab.ProblemUnder, StringComparison.Ordinal));
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(words));
        var again = Assert.Single(page.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && b.Content is "Try again");
        again.BringIntoView();
        Fingers.Draw(window);
        var hit = window.InputHitTest(Fingers.Middle(window, again)) as Visual;
        Assert.Contains(again, hit?.GetSelfAndVisualAncestors() ?? []);
        home.Drop();
        window.Close();
    });

    private static CannedSindri Board(string github)
    {
        var sindri = new CannedSindri();
        sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        sindri.On("GET /sindri/boards/brd_1", BoardAnswer(github));
        sindri.On("GET /sindri/board-cards/card_1", """{"card":{"version":1},"replies":[],"reply":{"availability":"ready","route":"terminal","target":"t1"}}""");
        return sindri;
    }

    private static string BoardAnswer(string github) =>
        $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{{{Card}}}],"prOnly":[],"leftBehind":0{{{github}}}}}""";

    private static BoardsViewModel Boards(HttpClient http)
    {
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var api = RemoteSindri.Client(http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, clock);
        return new BoardsViewModel(api, static () => RemoteSindri.Address(5000), clock: clock);
    }

    private static SessionRowView Session(string id) => new(
        "claude-code/" + id, "claude-code", "Claude", id, IdKnown: true, "running", Asking: null, "hook", Estimated: false, Repo: null, Worktree: null,
        new SessionHostView("tmux", "tmux", "tmux", 0, Terminal: null, Session: null, Pane: null, Socket: null), Lane: null, LaunchId: null, StartedAt: null, DateTimeOffset.UnixEpoch,
        new SessionFocusView("none", Possible: false, Why: null), Title: id, Pid: null);

    private static Window Show(Control view)
    {
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // why: on the wall the pill has the session's name too; the pane's stands after it
    private static double Top(Window window, string title, bool last = false)
    {
        var found = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && string.Equals(t.Text, title, StringComparison.Ordinal));
        return (last ? found.Last() : found.First()).TranslatePoint(default, window)!.Value.Y;
    }

    private static Task<bool> OnUi(double text, Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SurpriseLinesTests).Assembly).Dispatch(
        async () =>
        {
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, text);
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
