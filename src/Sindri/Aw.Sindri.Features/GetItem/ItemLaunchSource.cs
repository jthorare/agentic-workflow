using Aw.Kernel;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.GetItem;

/// <summary>Reads the projections an item's launch block needs and hands them to <see cref="LaunchOptions.For"/>, which decides.</summary>
/// <param name="launches">The item's launches.</param>
/// <param name="targets">The last probe with budgets.</param>
/// <param name="approvals">The approved profile: launch settings and repo paths.</param>
/// <param name="catalog">The agent catalog.</param>
/// <param name="picker">The agent an open takes when nobody chose one.</param>
/// <param name="clock">Now.</param>
internal sealed class ItemLaunchSource(ILaunchViews launches, LaunchTargetsReader targets, IApprovedProfile approvals, IAgentCatalog catalog, AgentPicker picker, TimeProvider clock) : IItemLaunchSource
{
    public async ValueTask<Result<ItemLaunch>> For(ItemRow item, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        var own = await launches.ForItem(item.Id, cancellationToken).ConfigureAwait(false);
        if (own.IsError)
        {
            return own.Error;
        }

        var probe = await targets.Read(cancellationToken).ConfigureAwait(false);
        return probe.IsError ? probe.Error : await Decide(item, own.Value, probe.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<ItemLaunch>> Decide(ItemRow item, IReadOnlyList<LaunchRow> own, LaunchTargets probe, CancellationToken cancellationToken)
    {
        var approved = await approvals.ForRead(cancellationToken).ConfigureAwait(false);
        if (approved.IsError)
        {
            return approved.Error;
        }

        var profile = approved.Value?.Profile;
        var first = await picker.First(cancellationToken).ConfigureAwait(false);
        return LaunchOptions.For(new LaunchOptionInputs
        {
            Item = item,
            Launches = own,
            Probe = probe,
            Settings = profile?.Launch,
            First = first.IsSuccess ? first.Value.Agent : null,
            RepoPath = item.Repo is { } named ? profile?.Repos?.FirstOrDefault(r => string.Equals(r.Name, named.Value, StringComparison.Ordinal))?.Path : null,
            InCatalog = id => catalog.Resolve(id) is not null,
            Now = clock.GetUtcNow(),
        });
    }
}
