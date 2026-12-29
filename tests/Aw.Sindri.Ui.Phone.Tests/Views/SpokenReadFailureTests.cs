using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A failed read of a tab is said once, and only while its page is in front and the app is not covered.</summary>
[Trait("Lane", "integration")]
public sealed class SpokenReadFailureTests : IDisposable
{
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress"],"autoMove":false}""";

    // why: a route with no answer drops the connection, so every read of this one fails
    private readonly CannedSindri _sindri = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly List<(string Words, bool Interrupts)> _said = [];
    private readonly HttpClient _http;
    private readonly SindriApiClient _api;
    private bool _covered;

    public SpokenReadFailureTests()
    {
        _http = new HttpClient(_sindri);
        _api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
    }

    public void Dispose() => _http.Dispose();

    [Theory]
    [InlineData("Boards")]
    [InlineData("Needs You")]
    [InlineData("Usage")]
    public Task A_failed_read_is_said_once_and_not_again_at_the_next_read(string tab) => OnUi(async () =>
    {
        var (page, load, problem) = Page(tab);
        var (window, marks) = Show(page);

        await load();
        Look(marks);
        await load();
        Look(marks);
        _clock.Advance(TimeSpan.FromSeconds(10));
        await load();
        Look(marks);

        Assert.Equal([(problem()!, true)], _said);
        window.Close();
    });

    [Theory]
    [InlineData("Boards")]
    [InlineData("Needs You")]
    [InlineData("Usage")]
    public Task A_failed_read_of_a_page_that_is_not_in_front_is_not_said(string tab) => OnUi(async () =>
    {
        var (page, load, problem) = Page(tab);
        var (window, marks) = Show(page);

        page.IsVisible = false;
        Look(marks);
        await load();
        Look(marks);
        page.IsVisible = true;
        Look(marks);

        Assert.NotNull(problem());
        Assert.Empty(_said);
        window.Close();
    });

    [Theory]
    [InlineData("Boards")]
    [InlineData("Needs You")]
    [InlineData("Usage")]
    public Task A_failed_read_under_the_lock_is_not_said(string tab) => OnUi(async () =>
    {
        var (page, load, problem) = Page(tab);
        var (window, marks) = Show(page);

        _covered = true;
        await load();
        Look(marks);
        _covered = false;
        Look(marks);

        Assert.NotNull(problem());
        Assert.Empty(_said);
        window.Close();
    });

    // why: a person who scrolled the list down has asked for nothing, and the failure over it is news all the same
    [Fact]
    public Task A_failure_above_what_is_scrolled_to_is_said() => OnUi(() =>
    {
        using var page = new SpokenPage();
        page.Urgent.Classes.Add("once");
        page.Urgent.Margin = new Thickness(0, -2000, 0, 2000);
        page.Open();

        page.Urgent.Text = "Couldn't read the boards";
        page.Look();

        Assert.Equal([("Couldn't read the boards", true)], page.Said);
        return Task.CompletedTask;
    });

    // why: on the closed phone the card's page hides the list and the failure over it, which is not a new failure when it shows again
    [Fact]
    public Task A_failure_that_was_said_is_not_said_again_after_a_card_was_open() => OnUi(async () =>
    {
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{"card":{"id":"card_1","column":"In Progress","title":"First","version":1}}],"prOnly":[],"leftBehind":0}}""");
        var tab = new BoardsViewModel(_api, Address, doors: null, _clock);
        var (window, marks) = Show(new BoardsView { DataContext = tab });
        await tab.Load();
        Look(marks);
        _sindri.Drop("GET /sindri/boards");
        await tab.Load();
        Look(marks);
        var failure = tab.Problem!;

        tab.Panes.Pick("card_1");
        await tab.Reading;
        Look(marks);
        _clock.Advance(TimeSpan.FromSeconds(10));
        await tab.Panes.Back.Run();
        Look(marks);

        Assert.Single(_said, said => string.Equals(said.Words, failure, StringComparison.Ordinal));
        window.Close();
    });

    private static Uri Address() => RemoteSindri.Address(5000);

    private (UserControl View, Func<Task> Load, Func<string?> Problem) Page(string tab)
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

    // the page has been up for a while
    private (Window Window, SpokenMarks Marks) Show(Control page)
    {
        var view = new Panel { Children = { page } };
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        var marks = new SpokenMarks(view, new PhoneVoice((words, interrupts) => _said.Add((words, interrupts)), _clock), () => _covered);
        Look(marks);
        _clock.Advance(TimeSpan.FromSeconds(2));
        return (window, marks);
    }

    private static void Look(SpokenMarks marks)
    {
        Dispatcher.UIThread.RunJobs();
        marks.Look();
    }

    private static Task OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SpokenReadFailureTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
