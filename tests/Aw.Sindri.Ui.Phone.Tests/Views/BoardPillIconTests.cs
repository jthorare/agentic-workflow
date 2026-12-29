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

/// <summary>A board's icon and name on the pills that pick a board (issue 6105): the icon stands before the name and is read by VoiceOver only when two names meet, and then the repo follows the name too.</summary>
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
    public Task The_icon_stands_before_the_name_and_is_not_spoken(string icon, string drawn) => OnUi(async () =>
    {
        Boards(Row("brd_1", "Sprint", icon), Row("brd_2", "Later", icon: null));

        var pills = await Pills();

        Assert.Equal([drawn, "Later"], pills.Select(static p => p.Content as string ?? string.Empty), StringComparer.Ordinal);
        Assert.Equal(["Sprint, selected", "Later"], pills.Select(static p => AutomationProperties.GetName(p) ?? string.Empty), StringComparer.Ordinal);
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

        Assert.Equal(["Sprint, A, selected", "Sprint, B"], pills.Select(static p => AutomationProperties.GetName(p) ?? string.Empty), StringComparer.Ordinal);
    });

    [Fact]
    public Task Two_boards_of_one_name_and_no_icon_are_told_apart_by_their_repos() => OnUi(async () =>
    {
        Boards(Row("brd_1", "Sprint", icon: null, "acme/shop"), Row("brd_2", "Sprint", icon: null, "acme/site"), Row("brd_3", "Later", icon: null, "acme/shop"));

        var pills = await Pills();

        string[] said = ["Sprint \u00B7 acme/shop", "Sprint \u00B7 acme/site", "Later"];
        Assert.Equal(said, Drawn(pills), StringComparer.Ordinal);
        Assert.Equal(["Sprint \u00B7 acme/shop, selected", "Sprint \u00B7 acme/site", "Later"], Spoken(pills), StringComparer.Ordinal);
    });

    [Fact]
    public Task Names_that_differ_only_in_what_is_not_seen_meet() => OnUi(async () =>
    {
        Boards(Row("brd_1", "Sprint", "A", "acme/shop"), Row("brd_2", "Spr\u200Bint", "B", "acme/\u202Esite"));

        var pills = await Pills();

        Assert.Equal(["A Sprint \u00B7 acme/shop", "B Sprint \u00B7 acme/site"], Drawn(pills), StringComparer.Ordinal);
        Assert.Equal(["Sprint \u00B7 acme/shop, A, selected", "Sprint \u00B7 acme/site, B"], Spoken(pills), StringComparer.Ordinal);
    });

    [Fact]
    public Task A_name_is_drawn_and_spoken_without_hidden_and_direction_characters() => OnUi(async () =>
    {
        Boards(Row("brd_1", "Spr\u200Bint", icon: null), Row("brd_2", "\u202ELater\u2066", icon: null));

        var pills = await Pills();

        Assert.Equal(["Sprint", "Later"], Drawn(pills), StringComparer.Ordinal);
        Assert.Equal(["Sprint, selected", "Later"], Spoken(pills), StringComparer.Ordinal);
    });

    [Fact]
    public Task A_name_with_nothing_to_see_is_shown_as_the_boards_id() => OnUi(async () =>
    {
        Boards(Row("brd_1", "Sprint", icon: null), Row("brd_2", "\u200B", icon: null));

        var pills = await Pills();

        Assert.Equal(["Sprint", "brd_2"], Drawn(pills), StringComparer.Ordinal);
    });

    [Theory]
    [InlineData("\u200B", "Sprint")]
    [InlineData("\u202EQA", "QA Sprint")]
    [InlineData("\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F", "\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F Sprint")]
    public Task An_icon_is_cleaned_and_Englands_flag_stays_whole(string icon, string drawn) => OnUi(async () =>
    {
        Boards(Row("brd_1", "Sprint", icon), Row("brd_2", "Later", icon: null));

        var pills = await Pills();

        Assert.Equal([drawn, "Later"], Drawn(pills), StringComparer.Ordinal);
        Assert.Equal(["Sprint, selected", "Later"], Spoken(pills), StringComparer.Ordinal);
    });

    [Fact]
    public Task The_picked_board_and_the_picked_column_are_said_as_selected() => OnUi(async () =>
    {
        Boards(Row("brd_1", "Sprint", icon: null), Row("brd_2", "Later", icon: null));

        var pills = await Pills(columns: true);

        Assert.Equal(["Sprint, selected", "Later", "To Do 0, selected"], Spoken(pills), StringComparer.Ordinal);
    });

    [Fact]
    public Task The_open_PRs_left_behind_pill_is_said_as_selected_and_no_column_pill_is() => OnUi(async () =>
    {
        _sindri.On("GET /sindri/boards/brd_1", """{"boards":null,"board":{"board":{"id":"brd_1","name":"Sprint","columns":["To Do"]},"cards":[],"prOnly":[{"column":"To Do","pr":{"pr":"o/r#4","title":"Old one","author":null,"url":null,"draft":false,"review":null,"ci":null,"conflict":null,"updatedAt":"2026-01-01T00:00:00Z","radar":"stale_idle"}}],"leftBehind":1}}""");
        Boards(Row("brd_1", "Sprint", icon: null));
        await _tab.Load();

        await _tab.LeftBehind!.Open.Run();
        var pills = await Pills(columns: true);

        Assert.Equal(["To Do 1", "PRs left behind 1, selected"], Spoken(pills), StringComparer.Ordinal);
    });

    private static IEnumerable<string> Drawn(List<Button> pills) => pills.Select(static p => p.Content as string ?? string.Empty);

    private static IEnumerable<string> Spoken(List<Button> pills) => pills.Select(static p => AutomationProperties.GetName(p) ?? string.Empty);

    private static string Row(string id, string name, string? icon, string? repo = null) =>
        $$"""{"id":"{{id}}","name":"{{name}}","repo":{{Json(repo)}},"icon":{{Json(icon)}}}""";

    private static string Json(string? text) => text is null ? "null" : $"\"{text}\"";

    private static Task OnUi(Func<Task> test) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardPillIconTests).Assembly).Dispatch(
        async () =>
        {
            await test();
            return true;
        },
        TestContext.Current.CancellationToken);

    private void Boards(params string[] rows) => _sindri.On("GET /sindri/boards", $$"""{"boards":[{{string.Join(',', rows)}}]}""");

    // the board pills, and with columns the column pills too
    private async Task<List<Button>> Pills(bool columns = false)
    {
        await _tab.Load();
        var window = new Window { Width = 381, Height = 678, Content = new BoardsView { DataContext = _tab } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var pills = window.GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && b.DataContext is PhoneChoice && b.Content is string label && (columns || !label.EndsWith(" 0", StringComparison.Ordinal)))
            .ToList();
        window.Close();
        return pills;
    }
}
