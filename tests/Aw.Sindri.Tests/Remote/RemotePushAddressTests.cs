using Aw.Sindri.Contracts.Routes;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Testing.PhonePush;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// PUT and DELETE /app/push: a paired device gives its Apple address, or takes it back, for itself only. The address names one phone, so no
/// answer, log line, ledger event or status holds it.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemotePushAddressTests(RemoteHost host) : IClassFixture<RemoteHost>
{
    private const string Address = "7f3a91c04d5e48b2a6c1d0e9f8b7a6c5d4e3f2a1b0c9d8e7f6a5b4c3d2e1f0a9";

    private static readonly HumanToken _token = new("token-of-the-log-test");

    private static string Ask(string token, string environment) => JsonSerializer.Serialize(new { token, environment });

    [Fact]
    public async Task A_device_sets_and_clears_only_its_own_address()
    {
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);
        var (phone, credential) = await host.Device("phone");
        var (laptop, _) = await host.Device("laptop");

        var set = await host.Remote.Ask(CallerRequests.Put("/app/push", Ask(Address, "production"), RemoteHost.Bearer(credential)));
        var on = (await Notified(phone), await Notified(laptop));
        var cleared = await host.Remote.Ask(CallerRequests.Delete("/app/push", RemoteHost.Bearer(credential)));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.NoContent), (set.Status, cleared.Status));
        Assert.Equal((true, false), on);
        Assert.False(await Notified(phone));
    }

    [Fact]
    public async Task Partial_updates_keep_other_switches_and_remote_off_resets_all_three()
    {
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);
        var (phone, credential) = await host.Device();
        var store = host.App.Services.GetRequiredService<IPairedDeviceStore>();
        var cancel = TestContext.Current.CancellationToken;
        var first = JsonSerializer.Serialize(new { token = Address, environment = "sandbox", categories = new { needsYou = false, mateUpdate = false } });
        var second = JsonSerializer.Serialize(new { token = Address, environment = "production", categories = new { prReady = false } });
        foreach (var body in new[] { first, second, Ask(Address, "production") })
        {
            Assert.Equal(HttpStatusCode.OK, (await host.Remote.Ask(CallerRequests.Put("/app/push", body, RemoteHost.Bearer(credential)))).Status);
        }

        Assert.Equal(new PushCategories(NeedsYou: false, PrReady: false, MateUpdate: false), (await store.PushTargets(cancel)).Value.Single(t => t.Device.Id == phone).Address.Categories);
        _ = await store.SetEnabled(enabled: false, "human:cli", cancel);
        Assert.Empty((await store.PushTargets(cancel)).Value);
        Assert.False((await store.SetPushAddress(phone, Address, "sandbox", categories: null, cancel)).Value);
        _ = await store.SetEnabled(enabled: true, "human:cli", cancel);
        Assert.True((await store.SetPushAddress(phone, Address, "sandbox", categories: null, cancel)).Value);
        Assert.Equal(new PushCategories(), Assert.Single((await store.PushTargets(cancel)).Value).Address.Categories);
    }

    [Theory]
    [InlineData("", "sandbox")]
    [InlineData("not-hex-not-hex-not-hex-not-hex-not-hex", "sandbox")]
    [InlineData("abcd", "sandbox")]
    [InlineData(Address, "staging")]
    [InlineData(Address, "")]
    public async Task A_bad_address_is_refused_without_being_repeated(string token, string environment)
    {
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);
        var (phone, credential) = await host.Device();

        var refused = await host.Remote.Ask(CallerRequests.Put("/app/push", Ask(token, environment), RemoteHost.Bearer(credential)));

        Assert.Equal(HttpStatusCode.BadRequest, refused.Status);
        Assert.False(await Notified(phone));
        if (token.Length > 0)
        {
            Assert.DoesNotContain(token, refused.Body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Nobody_without_a_device_has_an_address()
    {
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);

        var noCredential = await host.Remote.Ask(CallerRequests.Put("/app/push", Ask(Address, "sandbox")));
        var owner = await host.Owner.Ask(CallerRequests.Put("/app/push", Ask(Address, "sandbox"), CallerRequests.Human(host.Token.Value)));
        var noCredentialDelete = await host.Remote.Ask(CallerRequests.Delete("/app/push"));
        var ownerDelete = await host.Owner.Ask(CallerRequests.Delete("/app/push", CallerRequests.Human(host.Token.Value)));
        (string Name, string Value)[] session = [(SindriHeaders.Caller, "session"), (SindriHeaders.Token, host.Token.Value)];
        var agent = await host.Owner.Ask(CallerRequests.Put("/app/push", Ask(Address, "sandbox"), session));
        var agentDelete = await host.Owner.Ask(CallerRequests.Delete("/app/push", session));

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.NotFound), (noCredential.Status, owner.Status));
        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.NotFound), (noCredentialDelete.Status, ownerDelete.Status));
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (agent.Status, agentDelete.Status));
    }

    [Fact]
    public async Task The_answer_says_whether_this_computer_can_send_and_nothing_else()
    {
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);
        var (_, credential) = await host.Device();
        await using var keyed = new RemoteHost { More = static services => services.AddSingleton<IPhonePush>(new FakePhonePush()) };
        await keyed.InitializeAsync();
        Assert.Equal(HttpStatusCode.OK, (await keyed.On()).Status);
        var (_, other) = await keyed.Device();

        var without = await host.Remote.Ask(CallerRequests.Put("/app/push", Ask(Address, "sandbox"), RemoteHost.Bearer(credential)));
        var with = await keyed.Remote.Ask(CallerRequests.Put("/app/push", Ask(Address, "sandbox"), RemoteHost.Bearer(other)));

        Golden.Match(without.Body + "\n" + with.Body + "\n", typeof(RemotePushAddressTests).Assembly, "Golden/Remote/push-answers.txt", Normalization.None);
    }

    [Fact]
    public async Task Revoke_forgets_the_address()
    {
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);
        var (phone, credential) = await host.Device();
        _ = await host.Remote.Ask(CallerRequests.Put("/app/push", Ask(Address, "sandbox"), RemoteHost.Bearer(credential)));

        Assert.Equal(HttpStatusCode.OK, (await host.Revoke(phone)).Status);
        var after = await host.Remote.Ask(CallerRequests.Put("/app/push", Ask(Address, "sandbox"), RemoteHost.Bearer(credential)));

        Assert.Equal(HttpStatusCode.Unauthorized, after.Status);
        Assert.False(await Notified(phone));
    }

    [Fact]
    public async Task The_address_is_in_no_log_line_ledger_event_or_status()
    {
        using var home = new TempHome();
        using var logs = new ListLoggerFactory();
        var port = TestPort.Free();
        await using var app = await CallerHost.Start(n => n switch { "AW_SINDRI_HOME" => home.Path, RemotePorts.Variable => port.ToString(CultureInfo.InvariantCulture), _ => null }, _token,
            more: services => services.AddSingleton<ILoggerFactory>(logs));
        using var owner = new HttpClient { BaseAddress = new Uri(app.Urls.First()), Timeout = TimeSpan.FromSeconds(15) };
        using var remote = new HttpClient(new SocketsHttpHandler { UseCookies = false }) { BaseAddress = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}")), Timeout = TimeSpan.FromSeconds(15) };
        var human = CallerRequests.Human(_token.Value);
        _ = await owner.Ask(CallerRequests.Post("/sindri/remote/on", json: null, human));
        var code = Text(await owner.Ask(CallerRequests.Post("/sindri/remote/pair-codes", json: null, human)), "code");
        var credential = Text(await remote.Ask(CallerRequests.Post("/app/pair", JsonSerializer.Serialize(new { code, name = "phone" }),
            (RemoteRequestRules.MarkerHeader, RemoteRequestRules.MarkerValue))), "token");

        var set = await remote.Ask(CallerRequests.Put("/app/push", Ask(Address, "production"), RemoteHost.Bearer(credential)));
        var bad = await remote.Ask(CallerRequests.Put("/app/push", Ask(Address, "staging"), RemoteHost.Bearer(credential)));
        var status = await owner.Ask(CallerRequests.Get("/sindri/remote", human));
        var ledger = await owner.Ask(CallerRequests.Get("/sindri/ledger?max=200", human));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.BadRequest), (set.Status, bad.Status));
        Assert.Contains("\"notifications\":true", status.Body, StringComparison.Ordinal);
        Assert.Contains("SetPushAddress", ledger.Body, StringComparison.Ordinal);   // the ledger is the one these calls wrote to
        var lines = string.Join('\n', logs.Logger.Lines.Concat(logs.Logger.Exceptions.Select(static e => e.ToString())));
        Assert.All((string[])[lines, ledger.Body, status.Body, bad.Body], text => Assert.DoesNotContain(Address, text, StringComparison.OrdinalIgnoreCase));
    }

    private static string Text(Answer answer, string property) =>
        JsonDocument.Parse(answer.Body).RootElement.GetProperty(property).GetString() ?? throw new InvalidOperationException("no " + property + " in the answer");

    private async Task<bool> Notified(DeviceId id)
    {
        var devices = await host.App.Services.GetRequiredService<IPairedDeviceStore>().Devices(TestContext.Current.CancellationToken);
        return devices.Value.Single(d => d.Id == id).Notifications;
    }
}
