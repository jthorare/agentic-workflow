using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>The Boards tab as the app makes it.</summary>
[Trait("Lane", "unit")]
public sealed class BoardsTabTests
{
    [Fact]
    public async Task Open_terminal_puts_the_session_s_terminal_over_the_tabs_under_the_card_s_title()
    {
        const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress"],"autoMove":false}""";
        const string Card = """{"card":{"id":"card_1","column":"In Progress","title":"Fix the thing","version":1},"latestRun":{"runId":"b@1:1","workflow":"b","status":"running","launchSession":"claude-code/snd-1"}}""";
        using var sindri = new CannedSindri();
        sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{{{Card}}}],"prOnly":[],"leftBehind":0}}""");
        using var http = new HttpClient(sindri);
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var computer = new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev");
        var pages = new List<PhonePage>();
        var context = new PhoneTabContext(computer, RemoteSindri.Client(http, secrets, computer.Id, clock), static () => RemoteSindri.Address(5000), new FakeAppLock(), secrets, clock, pages.Add);

        var tab = Assert.IsType<BoardsViewModel>(PhoneTabs.All.Single(static t => string.Equals(t.Label, "Boards", StringComparison.Ordinal)).Make(context));
        await tab.Load();
        tab.Panes.Pick("card_1");
        await tab.Reading;
        await Assert.Single(tab.Cards).OpenTerminal.Run();

        var page = Assert.Single(pages);
        Assert.Equal("Fix the thing", page.Label);
        _ = Assert.IsType<TerminalSheet>(page.Model);
    }

    [Fact]
    public async Task A_board_says_from_when_it_is_after_a_lost_link_or_a_failed_read()
    {
        const string Row = """{"id":"brd_1","name":"Sprint","columns":["In Progress"],"autoMove":false}""";
        const string Board = $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[],"prOnly":[],"leftBehind":0}}""";
        using var sindri = new CannedSindri();
        sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        sindri.On("GET /sindri/boards/brd_1", Board);
        using var http = new HttpClient(sindri);
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = ComputerId.Create("studio").Value;
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        var tab = new BoardsViewModel(RemoteSindri.Client(http, secrets, computer, clock), static () => RemoteSindri.Address(5000), clock: clock);
        await tab.Load();
        Assert.Null(tab.Old);

        ((IPhoneTab)tab).Keep(picture: true);
        Assert.StartsWith("Last read ", tab.Old, StringComparison.Ordinal);
        await tab.Load();
        Assert.Null(tab.Old);

        sindri.Drop("GET /sindri/boards/brd_1");
        await tab.Load();
        Assert.NotNull(tab.Problem);
        Assert.StartsWith("Last read ", tab.Old, StringComparison.Ordinal);

        sindri.On("GET /sindri/boards/brd_1", Board);
        await tab.Load();
        Assert.Null(tab.Old);
    }
}
