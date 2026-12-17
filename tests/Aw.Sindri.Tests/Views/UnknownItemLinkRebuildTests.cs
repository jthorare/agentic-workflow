using Aw.Kernel.Ids;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Server;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Server;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Views;

/// <summary>
/// A ledger that already holds an 'item.linked' about an item that was never created (issue 5259): 'sindri views rebuild' over it, through every registered projection, reaches the head,
/// leaves no row for that item, and the projector's log names the event it passed over.
/// </summary>
public sealed class UnknownItemLinkRebuildTests : IDisposable
{
    private static readonly ItemId _real = ItemId.From("ITM-" + new string('1', 32));
    private static readonly ItemId _neverMade = ItemId.From("ITM-" + new string('9', 32));
    private static readonly RecordKey _run = RecordKey.From("sindri:run/nightly@1:1");
    private readonly string _stateRoot = Directory.CreateTempSubdirectory("aw-sindri-di-test-").FullName;
    private readonly SliceHarness _h = new();
    private readonly InMemoryViewStore _views = new(SliceHarness.Json);
    private readonly ListLogger<Projector> _log = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task A_rebuild_over_a_ledger_with_a_link_for_an_item_that_was_never_created_ends_at_the_head()
    {
        _ = await _h.HoldLease();
        await Append(EventTypes.ItemCreated, new ItemCreated(_h.Ids.New<CommandId>(), _real, "Ship it", Repo: null, Link: null, Body: null, Owner: null), _real);
        await Append(EventTypes.ItemLinked, new ItemLinked(_h.Ids.New<CommandId>(), _neverMade, _run, Alias: null), _neverMade);   // sequence 2: the bad event
        await Append(EventTypes.ItemLinked, new ItemLinked(_h.Ids.New<CommandId>(), _real, _run, Alias: null), _real);
        const long head = 3;
        await using var provider = Composition.Compose(new ServiceCollection(), name => name switch { "AW_STATE_DIR" => _stateRoot, _ => null }, new FakeTimeProvider()).BuildServiceProvider();
        var progress = new ProjectorProgress(_h.Clock);
        var projector = new Projector(_h.Store, _views, [.. provider.GetServices<IProjection>()], progress, _h.Callers, _h.Clock, _log);

        progress.RequestRebuild();
        var pass = await projector.CatchUp(Token);

        Assert.Equal(ProjectorPass.CaughtUp, pass);
        var status = progress.Current;
        Assert.True(status is { Stalled: false, Rebuilding: false, StalledAt: null }, "the views must not be stalled");
        Assert.Equal((head, head), (status.Cursor, status.LedgerHead));
        Assert.Equal(_real, Assert.Single((await _views.List<ItemRow>(ViewNames.Items, Token)).Value).Id);
        Assert.Equal(_real, Assert.Single((await _views.List<ItemLinkRow>(ViewNames.ItemLinks, Token)).Value).Item);   // no dangling link row for the unknown item
        var line = Assert.Single(_log.Lines, static l => l.Contains("passed over", StringComparison.Ordinal));
        Assert.Contains("item.linked at 2", line, StringComparison.Ordinal);
        Assert.Contains(_neverMade.Value, line, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        if (Directory.Exists(_stateRoot))
        {
            Directory.Delete(_stateRoot, recursive: true);
        }
    }

    private async Task Append<TPayload>(string type, TPayload payload, ItemId item)
    {
        var entry = _h.Events.Entry(type, payload, $"{type}:{item.Value}", item.Value);
        var appended = await _h.Store.Append(entry, _h.Held.Current!, Token);
        Assert.True(appended.IsSuccess, appended.IsError ? appended.Error.ToString() : null);
    }
}
