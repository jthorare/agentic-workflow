using Avalonia.Automation;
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

/// <summary>A card says how many of its issue's subtasks are done and which issue it is part of, as on the desktop (issue 6105).</summary>
[Trait("Lane", "integration")]
public sealed class BoardCardFamilyTests : IDisposable
{
    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly BoardsViewModel _tab;

    public BoardCardFamilyTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, new FakeTimeProvider(KnownInstants.Epoch));
        _tab = new BoardsViewModel(api, static () => RemoteSindri.Address(5000));
        _sindri.On("GET /sindri/boards", """{"boards":[{"id":"brd_1","name":"Sprint"}]}""");
    }

    public void Dispose() => _http.Dispose();

    [Theory]
    [InlineData(""","subtasks":{"done":2,"total":5,"children":[]}""", "2 of 5 done")]
    [InlineData(""","partOf":"AW-1" """, "Part of AW-1")]
    [InlineData(""","partOf":"AW\u200B-1","subtasks":{"done":2,"total":5,"children":[]}""", "2 of 5 done \u00B7 Part of AW-1")]
    public Task The_open_card_says_its_subtasks_and_its_parent(string family, string said) => OnUi(async () =>
    {
        Card(family.Replace("\\u200B", "\u200B", StringComparison.Ordinal));

        var window = await Open();

        Assert.Contains(said, Shown(window), StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task The_line_follows_the_next_read() => OnUi(async () =>
    {
        Card(""","subtasks":{"done":2,"total":5,"children":[]}""");
        var window = await Open();
        Card(""","subtasks":{"done":3,"total":5,"children":[]}""");

        await _tab.Load();
        Dispatcher.UIThread.RunJobs();

        Assert.Contains("3 of 5 done", Shown(window), StringComparer.Ordinal);
        window.Close();
    });

    [Theory]
    [InlineData(""","subtasks":{"done":2,"total":5,"children":[]},"partOf":"AW-400" """, "2 of 5 subtasks done, part of AW-400")]
    [InlineData(""","subtasks":{"done":2,"total":5,"children":[]}""", "2 of 5 subtasks done")]
    [InlineData(""","partOf":"AW-400" """, "Part of AW-400")]
    public Task VoiceOver_says_that_the_count_is_of_subtasks(string family, string spoken) => OnUi(async () =>
    {
        Card(family);

        var window = await Open();

        var names = window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => AutomationProperties.GetName(t) ?? string.Empty);
        Assert.Contains(spoken, names, StringComparer.Ordinal);
        window.Close();
    });

    [Theory]
    [InlineData("")]
    [InlineData(""","subtasks":{"done":0,"total":0,"children":[]}""")]
    public Task A_card_with_nothing_to_count_and_no_parent_has_no_line(string family) => OnUi(async () =>
    {
        Card(family);

        var window = await Open();

        Assert.Null(_tab.Cards[0].Family);
        window.Close();
    });

    private static IEnumerable<string> Shown(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text ?? string.Empty);

    private static Task OnUi(Func<Task> test) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardCardFamilyTests).Assembly).Dispatch(
        async () =>
        {
            await test();
            return true;
        },
        TestContext.Current.CancellationToken);

    private void Card(string family) => _sindri.On(
        "GET /sindri/boards/brd_1",
        $$$"""{"boards":null,"board":{"board":{"id":"brd_1","name":"Sprint","columns":["To Do"]},"cards":[{"card":{"id":"card_1","column":"To Do","title":"Export","version":1}{{{family}}}}],"prOnly":[],"leftBehind":0}}""");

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
