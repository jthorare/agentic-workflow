using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Sandbox.Denials;

namespace Aw.Sindri.Host.Sandbox;

/// <summary>
/// The item and repo of every launch, read from the ledger (sandbox spec §3.6) and never from views.db, whose projector may lag: 'launch.started' names the item, 'item.created' the item's repo.
/// </summary>
/// <param name="ledger">The ledger, read-only.</param>
/// <param name="events">Reads a payload.</param>
internal sealed class LedgerLaunchOwnersAdapter(ILedgerReader ledger, EventFactory events) : ILaunchOwners
{
    public async ValueTask<IReadOnlyDictionary<LaunchId, LaunchOwner>> Read(CancellationToken cancellationToken)
    {
        var created = await LedgerRows.Read<ItemCreated>(ledger, events, EventTypes.ItemCreated, cancellationToken).ConfigureAwait(false);
        var started = await LedgerRows.Read<LaunchStarted>(ledger, events, EventTypes.LaunchStarted, cancellationToken).ConfigureAwait(false);
        if (created.IsError || started.IsError)
        {
            return new Dictionary<LaunchId, LaunchOwner>();   // an unreadable ledger names no owner: the list then shows no repo and Allow refuses, never guesses
        }

        var repos = new Dictionary<string, RepoName?>(StringComparer.Ordinal);
        foreach (var payload in created.Value)
        {
            repos[payload.Item.Value] = payload.Repo;
        }

        var owners = new Dictionary<LaunchId, LaunchOwner>();
        foreach (var payload in started.Value)
        {
            owners[payload.Launch] = new LaunchOwner(payload.Item, repos.GetValueOrDefault(payload.Item.Value));
        }

        return owners;
    }
}
