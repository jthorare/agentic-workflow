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

/// <summary>A board's icon on the pills that pick a board (issue 6105): drawn before the name, and not read by VoiceOver unless it tells two boards apart.</summary>
[Trait("Lane", "integration")]
public sealed class BoardPillIconTests : IDisposable
{
    private const string Board = """{"boards":null,"board":{"board":{"id":"brd_1","name":"Sprint","columns":["To Do"]},"cards":[],"prOnly":[],"leftBehind":0}}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly BoardsViewModel _tab;

    public BoardPillIconTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, new FakeTimeProvider(KnownInstants.Epoch));
        _tab = new BoardsViewModel(api, static () => RemoteSindri.Address(5000));
        _sindri.On("GET /sindri/boards/brd_1", Board);
    }

    public void Dispose() => _http.Dispose();

    [Theory]
    [InlineData("\U0001F680", "\U0001F680 Sprint")]
    [InlineData("QA", "QA Sprint")]
    [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467", "\U0001F468\u200D\U0001F469\u200D\U0001F467 Sprint")]
    public Task The_icon_stands_before_the_name_and_only_the_name_is_spoken(string icon, string drawn) => OnUi(async () =>
    {
        Boards(Row("brd_1", "Sprint", icon), Row("brd_2", "Later", icon: null));

        var pills = await Pills();

        Assert.Equal([drawn, "Later"], pills.Select(static p => p.Content as string ?? string.Empty), StringComparer.Ordinal);
        Assert.Equal(["Sprint", "Later"], pills.Select(static p => AutomationProperties.GetName(p) ?? string.Empty), StringComparer.Ordinal);
    });

    [Fact]
    public Task An_older_Sindri_that_sends_no_icon_shows_the_names_as_before() => OnUi(async () =>
    {
        Boards("""{"id":"brd_1","name":"Sprint"}""", """{"id":"brd_2","name":"Later"}""");

        var pills = await Pills();

        Assert.Equal(["Sprint", "Later"], pills.Select(static p => p.Content as string ?? string.Empty), StringComparer.Ordinal);
    });

    [Fact]
    public Task Two_boards_of_one_name_are_told_apart_aloud_by_their_icons() => OnUi(async () =>
    {
        Boards(Row("brd_1", "Sprint", "A"), Row("brd_2", "Sprint", "B"));

        var pills = await Pills();

        Assert.Equal(["Sprint, A", "Sprint, B"], pills.Select(static p => AutomationProperties.GetName(p) ?? string.Empty), StringComparer.Ordinal);
    });

    private static string Row(string id, string name, string? icon) =>
        $$"""{"id":"{{id}}","name":"{{name}}","icon":{{(icon is null ? "null" : $"\"{icon}\"")}}}""";

    private static Task OnUi(Func<Task> test) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardPillIconTests).Assembly).Dispatch(
        async () =>
        {
            await test();
            return true;
        },
        TestContext.Current.CancellationToken);

    private void Boards(params string[] rows) => _sindri.On("GET /sindri/boards", $$"""{"boards":[{{string.Join(',', rows)}}]}""");

    private async Task<List<Button>> Pills()
    {
        await _tab.Load();
        var window = new Window { Width = 381, Height = 678, Content = new BoardsView { DataContext = _tab } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var pills = window.GetVisualDescendants().OfType<Button>()
            .Where(static b => b.IsEffectivelyVisible && b.DataContext is PhoneChoice && b.Content is string label && !label.EndsWith(" 0", StringComparison.Ordinal))
            .ToList();
        window.Close();
        return pills;
    }
}
