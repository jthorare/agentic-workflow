using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

[Trait("Lane", "unit")]
public sealed class WallTests : IDisposable
{
    private const string List = """
        {"sessions":[{"ref":"claude-code:s1","provider":"claude-code","providerLabel":"Claude","id":"s1","idKnown":true,"state":"working","asking":null,"stateSource":"hook","estimated":false,"repo":null,"worktree":null,
        "host":{"kind":"tmux","label":"tmux","socketKind":null,"attachedClients":0,"terminal":null},"lane":null,"launchId":null,"startedAt":null,"since":"2026-01-01T00:00:00Z","focus":{"method":"none","possible":false,"why":null},"title":"the lane","pid":1}],
        "recentlyEnded":[],"problems":[],"counts":{"live":1,"asking":0,"outsideWorkflow":1},"empty":null,"asOf":"2026-01-01T00:00:00Z"}
        """;

    private readonly CannedSindri _sindri = new();
    private readonly FakeTerminals _terminals = new();
    private readonly HttpClient _http;
    private readonly WallViewModel _wall;

    public WallTests()
    {
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = ComputerId.Create("studio").Value;
        _http = new HttpClient(_sindri);
        _wall = new WallViewModel(RemoteSindri.Client(_http, secrets, computer, new FakeTimeProvider(KnownInstants.Epoch)), static () => RemoteSindri.Address(5000), _terminals);
        _sindri.On("GET /sindri/sessions", List);
    }

    public void Dispose() => _http.Dispose();

    private async Task Show()
    {
        _wall.Show(on: true);
        await _wall.Load();
    }

    private static async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 2000, "never got there");
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public void The_picked_session_shows_live_and_the_computer_is_never_resized_or_typed_into() => UiPump.Run(async () =>
    {
        var link = _terminals.Add();
        await Show();
        link.Say("""{"t":"ready","readOnly":false}""");
        link.Say("""{"t":"ping"}""");
        link.Say(FakeTerminals.Frame);
        await Until(() => _wall.IsLive);

        Assert.Equal("the lane", Assert.Single(_wall.Sessions).Name);
        Assert.Equal("hello from the mac", _wall.Grid!.RowText(0));
        Assert.Null(_wall.Status);
        Assert.Equal(["""{"t":"pong"}"""], _terminals.Sent, StringComparer.Ordinal);
    });

    [Fact]
    public void A_revoked_phone_is_told_why_and_the_old_picture_is_not_live() => UiPump.Run(async () =>
    {
        var link = _terminals.Add();
        _ = _terminals.Add(closeCode: 4401);
        await Show();
        link.Say(FakeTerminals.Frame);
        await Until(() => _wall.IsLive);

        link.Break();
        await _wall.Streaming;

        Assert.False(_wall.IsLive);
        Assert.Equal("This phone's access ended. Pair it again on the computer.", _wall.Status);
        Assert.False(_wall.CanRetry);
    });

    [Fact]
    public void Leaving_the_tab_closes_the_socket() => UiPump.Run(async () =>
    {
        var link = _terminals.Add();
        await Show();
        link.Say(FakeTerminals.Frame);
        await Until(() => _wall.IsLive);

        _wall.Show(on: false);
        await _wall.Streaming;

        Assert.True(link.Disposed);
        Assert.False(_wall.IsLive);
    });

    [Fact]
    public void Nothing_is_dialled_while_the_tab_is_not_shown() => UiPump.Run(async () =>
    {
        await _wall.Load();

        Assert.Empty(_terminals.Opened);
    });
}
