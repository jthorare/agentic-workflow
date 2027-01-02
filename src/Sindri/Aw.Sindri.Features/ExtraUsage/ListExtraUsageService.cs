using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.ExtraUsage;

/// <summary>Lists today's asks of the launches that still run. The names are the owner's, so only a person reads them.</summary>
/// <param name="store">The asks.</param>
/// <param name="files">Which launches are open.</param>
/// <param name="rows">Names an ask.</param>
/// <param name="callers">The caller.</param>
/// <param name="clock">The time.</param>
internal sealed class ListExtraUsageService(IExtraUsageStore store, ILaunchFiles files, ExtraUsageRows rows, ICallerContextAccessor callers, TimeProvider clock)
    : IService<ListExtraUsageRequest, ExtraUsageList>
{
    public async ValueTask<Result<ExtraUsageList>> Handle(ListExtraUsageRequest request, CancellationToken cancellationToken)
    {
        if (OwnerCaller.RefusalUnlessPerson(callers, "reading the agents at the daily cap") is { } refusal)
        {
            return refusal;
        }

        var asks = await store.ListAsync(clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (asks.IsError)
        {
            return asks.Error;
        }

        var shown = new List<ExtraUsageRow>();
        foreach (var ask in asks.Value.Where(a => files.IsOpen(a.Launch)))
        {
            shown.Add(await rows.Of(ask, cancellationToken).ConfigureAwait(false));
        }

        return new ExtraUsageList(shown);
    }
}
