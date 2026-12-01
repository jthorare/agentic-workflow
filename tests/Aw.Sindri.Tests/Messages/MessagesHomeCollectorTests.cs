using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Features.CollectMessagesHome;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Messages;

/// <summary>
/// M1i (messages spec §9.2, Home spec §3.2, §6.3): the Messages Home collector raises one `dm` or `mention` row per Needs reply thread of class 3 or 2, titled
/// with the sender and the place only, clears it when the thread leaves Needs reply, and raises nothing for class 1. The home.row.* events go to the ledger;
/// the test folds them into an in-memory Home view the way the projection does, so the next pass reads its own rows.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class MessagesHomeCollectorTests : IDisposable
{
    private const string Workspace = "T0HARBOR";
    private const string Sam = "D0SAM";
    private const string Pat = "D0PAT";
    private const string Harbor = "C0HARBOR";
    private const string SamKey = "slack:dm:T0HARBOR/D0SAM";

    private static readonly string[] _texts = ["can you ship the fare table today?", "and the group path too?", "review the fare table PR?", "thanks!", "on it"];

    private readonly SliceHarness _harness = new();
    private readonly MessagesHome _home;
    private readonly InMemoryHomeView _view = new();
    private LeaseGrant? _grant;

    public MessagesHomeCollectorTests()
    {
        _home = new MessagesHome(_harness.Clock);
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private DateTimeOffset Now => _harness.Clock.GetUtcNow();

    public void Dispose() => _home.Dispose();

    [Fact]
    public async Task Collector_raises_dm_row_once_per_episode()
    {
        await SamAsks("can you ship the fare table today?", minutesAgo: 5);

        var first = await Collect();
        var second = await Collect();

        Assert.Equal((1, 0, 1), (first.Value.Raised, first.Value.Cleared, first.Value.Tray));
        Assert.Equal((0, 0, 1), (second.Value.Raised, second.Value.Cleared, second.Value.Tray));
        _ = Assert.Single(await Events(EventTypes.HomeRowRaised));

        // I answer: the thread leaves Needs reply and the episode ends
        _ = await _home.Put(new StoredMessage(Sam, MessagesHome.Ts(Now.AddMinutes(-3)), ThreadTs: null, "U0JOI", "on it", Mine: true, NamesMe: false));
        var answered = await Collect();

        Assert.Equal((0, 1, 0), (answered.Value.Raised, answered.Value.Cleared, answered.Value.Tray));
        Assert.Null(await View(SamKey));

        // Sam asks again: a new episode, a second row
        await SamAsks("and the group path too?", minutesAgo: 1);
        var again = await Collect();

        Assert.Equal((1, 0, 1), (again.Value.Raised, again.Value.Cleared, again.Value.Tray));
        var raises = await Events(EventTypes.HomeRowRaised);
        Assert.Equal(2, raises.Count);

        // the Home row id is the Messages row key (M1h's Done and snooze write to it), and each episode's raise has a key of its own
        Assert.All(raises, e => Assert.StartsWith($"{EventTypes.HomeRowRaised}:{SamKey}:v", e.IdempotencyKey, StringComparison.Ordinal));
        Assert.NotEqual(raises[0].IdempotencyKey, raises[1].IdempotencyKey, StringComparer.Ordinal);
        Assert.Equal(HomeKind.Dm, (await View(SamKey))?.Kind);
    }

    [Fact]
    public async Task Home_row_title_holds_no_text()
    {
        await SamAsks("can you ship the fare table today?", minutesAgo: 5);
        await AdaNamesMe("<@U0JOI> review the fare table PR?", minutesAgo: 4);

        var ran = await Collect();

        Assert.Equal(2, ran.Value.Raised);
        var raised = await Events(EventTypes.HomeRowRaised);
        var rows = raised.Select(e => _harness.Events.Payload<HomeRowRaised>(e).Value.Row).ToList();
        Assert.Equal(["Ada Park, #harbor", "Sam Lee, DM"], rows.Select(static r => r.Title).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal([HomeKind.Mention, HomeKind.Dm], rows.OrderBy(static r => r.Title, StringComparer.Ordinal).Select(static r => r.Kind));
        Assert.All(await Events("home."), e => Assert.All(_texts, t => Assert.DoesNotContain(t, e.Envelope.Payload, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Class_1_thread_raises_no_home_row()
    {
        await _home.Conversation(Workspace, Pat, ConversationKind.Dm);
        _ = await _home.Put(new StoredMessage(Pat, MessagesHome.Ts(Now.AddMinutes(-5)), ThreadTs: null, "U0PAT", "thanks!", Mine: false, NamesMe: false));

        var ran = await Collect();

        Assert.Equal((0, 0, 0), (ran.Value.Raised, ran.Value.Cleared, ran.Value.Tray));
        Assert.Empty(await Events(EventTypes.HomeRowRaised));
    }

    private CollectMessagesHomeService Collector() => new(_home.Store, _view, _harness.Store, _harness.Events);

    private async Task<Result<CollectMessagesHomeResponse>> Collect()
    {
        _grant ??= await _harness.HoldLease();
        var ran = await Collector().Handle(new CollectMessagesHomeRequest(_grant, Now), Cancel);
        Assert.True(ran.IsSuccess, ran.IsError ? ran.Error.Message : null);
        await Fold();
        return ran;
    }

    private async Task SamAsks(string text, int minutesAgo)
    {
        await _home.Conversation(Workspace, Sam, ConversationKind.Dm);
        _home.Exec("INSERT OR IGNORE INTO users (id, workspace, name, real_name, display_name) VALUES ('U0SAM', 'T0HARBOR', 'sam', 'Sam Lee', 'Sam Lee')");
        _ = await _home.Put(new StoredMessage(Sam, MessagesHome.Ts(Now.AddMinutes(-minutesAgo)), ThreadTs: null, "U0SAM", text, Mine: false, NamesMe: false));
    }

    private async Task AdaNamesMe(string text, int minutesAgo)
    {
        Assert.True((await _home.Store.PutConversation(new StoredConversation(Workspace, Harbor, ConversationKind.Channel, "harbor", ExtShared: false), Cancel)).IsSuccess);
        _home.Exec("INSERT OR IGNORE INTO users (id, workspace, name, real_name, display_name) VALUES ('U0ADA', 'T0HARBOR', 'ada', 'Ada Park', 'Ada Park')");
        var root = MessagesHome.Ts(Now.AddMinutes(-minutesAgo));
        _ = await _home.Put(new StoredMessage(Harbor, root, root, "U0ADA", text, Mine: false, NamesMe: true));
    }

    private async Task<IReadOnlyList<LedgerEvent>> Events(string typePrefix)
    {
        var all = await _harness.Store.ReadAfter(0, 1000, Cancel);
        return [.. all.Value.Where(e => e.Envelope.Type.StartsWith(typePrefix, StringComparison.Ordinal))];
    }

    private async Task<HomeRow?> View(string key) => (await _view.Get(HomeRowId.From(key), Cancel)).Value;

    // the projection's part for the two events the collector writes: a raise puts the row, a clear removes it
    private async Task Fold()
    {
        foreach (var e in await Events("home.row."))
        {
            if (string.Equals(e.Envelope.Type, EventTypes.HomeRowRaised, StringComparison.Ordinal))
            {
                _view.Put(_harness.Events.Payload<HomeRowRaised>(e).Value.Row);
            }
            else if (string.Equals(e.Envelope.Type, EventTypes.HomeRowCleared, StringComparison.Ordinal))
            {
                _view.Remove(_harness.Events.Payload<HomeRowCleared>(e).Value.Id);
            }
        }
    }
}
