using System.Globalization;
using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Host.Remote;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.Jobs;
using Aw.Sindri.Tests.Remote;
using Aw.Sindri.Tests.StartSession;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aw.Sindri.Tests.WakeCardAgent;

/// <summary>
/// The phone's own wake body (tests/fixtures/phone-wake, written by the phone's tests) through the real remote port and wake route, as a paired phone. The
/// body names the seat it saw, so Sindri takes it when the seat still has that number and refuses it with SND-WAKE-004 when it has not.
/// </summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
[Lane(TestLane.Integration)]
public sealed class PhoneWakeRouteTests
{
    private const string Profile = GoldenHost.ProfileYaml + "repos:\n  - name: app\n    path: /work/app\n";
    private const string One = "11111111-1111-4111-8111-111111111111";
    private const string Two = "22222222-2222-4222-8222-222222222222";

    private static readonly BoardCardId _card = BoardCardId.From("crd-phone-1");
    private static readonly BoardCardId _other = BoardCardId.From("crd-phone-2");

    // why: a session belongs to one card, except between two cards of the same piece of work
    private static readonly BoardCardSource _work = new(BoardCardSource.Linear, "ENG-1");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact(Timeout = 120_000)]
    public async Task A_paired_phones_message_starts_the_cards_first_agent_and_then_reaches_it()
    {
        await using var phone = await Phone.Start(TestContext.Current.CancellationToken);

        var stale = await phone.Wake("running.json", Two);
        var first = await phone.Wake("first.json", One);
        Assert.Equal("started", Member(first, "outcome"));
        Assert.Equal(HttpStatusCode.Conflict, stale.Status);
        Assert.Contains("SND-WAKE-004", stale.Body, StringComparison.Ordinal);

        await phone.Started(first);
        var again = await phone.Wake("first.json", One);
        var late = await phone.Wake("first.json", "33333333-3333-4333-8333-333333333333");
        var running = await phone.Wake("running.json", Two);

        Assert.Equal((Member(first, "launch"), HttpStatusCode.OK), (Member(again, "launch"), again.Status));
        Assert.Equal(HttpStatusCode.Conflict, late.Status);
        Assert.Contains("SND-WAKE-004", late.Body, StringComparison.Ordinal);
        Assert.Equal("delivered", Member(running, "outcome"));
        Assert.Equal(["run the tests too"], phone.Terminal.Sent);
    }

    [Fact(Timeout = 120_000)]
    public async Task A_message_typed_for_an_agent_that_another_one_replaced_types_nothing()
    {
        await using var phone = await Phone.Start(TestContext.Current.CancellationToken);
        await phone.Started(await phone.Wake("first.json", One));
        await phone.Replaced();

        var late = await phone.Wake("running.json", Two);

        Assert.Equal(HttpStatusCode.Conflict, late.Status);
        using var refusal = JsonDocument.Parse(late.Body);
        Assert.Equal("SND-WAKE-004", refusal.RootElement.GetProperty("title").GetString());
        Assert.False(refusal.RootElement.GetProperty("kept").GetBoolean());
        Assert.Empty(phone.Terminal.Sent);
    }

    private static string? Member(Answer answer, string name)
    {
        Assert.True(answer.Status == HttpStatusCode.OK, answer.Body);
        using var body = JsonDocument.Parse(answer.Body);
        return body.RootElement.GetProperty(name).GetString();
    }

    private sealed class Phone(GoldenHost host, HttpClient remote, string credential, TypedLines terminal) : IAsyncDisposable
    {
        public TypedLines Terminal { get; } = terminal;

        public static async Task<Phone> Start(CancellationToken ct)
        {
            var terminal = new TypedLines();
            var port = TestPort.Free();
            var host = await GoldenHost.Start(temporary: true, ct, Profile,
                new Dictionary<string, string>(StringComparer.Ordinal) { [RemotePorts.Variable] = port.ToString(CultureInfo.InvariantCulture) },
                services => Real(services, port, terminal));
            host.Own(new JobHost.ViewsPump(host));   // a write waits for the views, and on the fake clock only a pump moves them
            await ViewScenarios.Append(host, EventTypes.BoardCreated, new BoardCreated(BoardId.From("brd-phone"), "Phone", DefaultBoard.Columns, Repo: "app"), "board.created:brd-phone", Token);
            await ViewScenarios.Append(host, EventTypes.BoardCardAdded, new BoardCardAdded(_card, BoardId.From("brd-phone"), DefaultBoard.Columns[0], "Fix it", IssueKey: null, PrimaryPr: null, _work), "board.card.added:phone", Token);
            await ViewScenarios.Append(host, EventTypes.BoardCardAdded, new BoardCardAdded(_other, BoardId.From("brd-phone"), DefaultBoard.Columns[0], "Also", IssueKey: null, PrimaryPr: null, _work), "board.card.added:other", Token);
            await ViewScenarios.CatchUp(host, Token);
            var on = await host.Http.Ask(CallerRequests.Post("/sindri/remote/on", json: null, CallerRequests.Human(host.Token.Value)));
            Assert.True(on.Status == HttpStatusCode.OK, on.Body);
            return new Phone(host, new HttpClient { BaseAddress = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}")) }, await Pair(host), terminal);
        }

        public async Task<Answer> Wake(string fixture, string id, BoardCardId? card = null)
        {
            var body = (await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "PhoneWake", fixture), Token))
                .Replace("<id>", id, StringComparison.Ordinal).Replace("<card>", (card ?? _card).Value, StringComparison.Ordinal);
            return await remote.Ask(CallerRequests.Post("/sindri/agents/wake", body, RemoteHost.Bearer(credential)));
        }

        // what the launcher records once the agent's session exists: from here the seat's number is 1
        public async Task Started(Answer started)
        {
            await ViewScenarios.CatchUp(host, Token);
            var launch = LaunchId.From(Member(started, "launch")!);
            var row = (await host.App.Services.GetRequiredService<IViewReader>().Get<LaunchRow>(ViewNames.Launches, launch.Value, Token)).Value!;
            await ViewScenarios.Append(host, EventTypes.LaunchStarted, new LaunchStarted(launch, row.Item, LaunchMode.Open, row.Target, SessionId.From("conversation"), "tab",
                new LaunchViewer("none", Label: null, ViewerOutcomeKind.Opened, Code: null, Detail: null), [], CatalogSource.Builtin, "hash"), "launch.outcome:" + launch.Value, Token);
            await ViewScenarios.CatchUp(host, Token);
        }

        // a second agent, started for another card, is linked to this one: the card's seat has a new number and another agent
        public async Task Replaced()
        {
            var second = await Wake("first.json", "44444444-4444-4444-8444-444444444444", _other);
            await Started(second);
            var session = "claude-code/" + LaunchSessionName.For(LaunchId.From(Member(second, "launch")!));
            await ViewScenarios.Append(host, EventTypes.BoardCardLinked, new BoardCardLinked(_card, BoardCardLinkKind.Session, session, From: null), "board.card.linked:second", Token);
            await ViewScenarios.CatchUp(host, Token);
        }

        public async ValueTask DisposeAsync()
        {
            var portFile = PortFile(remote.BaseAddress!.Port);
            remote.Dispose();
            await host.DisposeAsync();
            File.Delete(portFile);
        }

        private static string PortFile(int port) => Path.Combine(Path.GetTempPath(), "aw-phone-wake-" + port.ToString(CultureInfo.InvariantCulture));

        // the golden host fakes the remote port; a paired phone needs the real one. Nothing here starts a process or types into a real terminal
        private static void Real(IServiceCollection services, int port, TypedLines terminal)
        {
            _ = services.Replace(ServiceDescriptor.Singleton<IStartChecks>(new FakeStartChecks()));
            _ = services.Replace(ServiceDescriptor.Singleton<ICardReplyTerminal>(terminal));
            _ = services.Replace(ServiceDescriptor.Singleton<IRemoteListener>(sp => new RemoteListener(sp.GetRequiredService<RemoteEndpointSource>(), sp, TimeProvider.System,
                new RemoteListenerOptions(port, Named: true, SshTarget: null, PortFile: PortFile(port)))));
        }

        private static async Task<string> Pair(GoldenHost host)
        {
            var store = host.App.Services.GetRequiredService<IPairedDeviceStore>();
            _ = (await store.Mint(RemoteSecrets.Hash("phone-code"), RemoteSecrets.CodeLife, "human:cli", Token)).Value;
            _ = (await store.Pair(RemoteSecrets.Hash("phone-code"), RemoteSecrets.Hash("phone-credential-of-this-host"), "phone", Token)).Value;
            return "phone-credential-of-this-host";
        }
    }

    private sealed class TypedLines : ICardReplyTerminal
    {
        private readonly List<string> _sent = [];

        public IReadOnlyList<string> Sent => _sent;

        public ValueTask<TerminalInput> Input(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(TerminalInput.Ready);

        public ValueTask<bool> HasEmptyBox(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(true);

        public ValueTask<bool> HasDrawn(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(true);

        public ValueTask<bool> Holds(LaunchId launch, string line, CancellationToken cancellationToken) => ValueTask.FromResult(false);

        public ValueTask<CardReplySend> Send(LaunchId launch, string line, CancellationToken cancellationToken)
        {
            _sent.Add(line);
            return ValueTask.FromResult(CardReplySend.Sent);
        }
    }
}
