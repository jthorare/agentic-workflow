using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Meta.Core.HookCosts;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.HookCosts;

/// <summary>Reports the hook cost records per provider and hook, then runs the budget check and adds what it found.</summary>
/// <param name="files">The session files.</param>
/// <param name="budgets">The budget check.</param>
/// <param name="clock">Dates "since".</param>
internal sealed class HookCostsService(IHookCostFiles files, HookBudgetCheck budgets, TimeProvider clock) : IService<HookCostsRequest, HookCostsResponse>
{
    public async ValueTask<Result<HookCostsResponse>> Handle(HookCostsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var listed = await files.List(cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        DateTimeOffset? from = request.Since is { } since ? clock.GetUtcNow() - since : null;
        var (sessions, skipped, records) = (0, HookCostSkips.None, new List<HookCostRecord>());
        foreach (var file in listed.Value.Where(f => Wanted(f, request.Session, from)))
        {
            var text = await files.Read(file.Session, cancellationToken).ConfigureAwait(false);
            if (text.IsError)
            {
                return text.Error;
            }

            if (text.Value is { } lines)
            {
                var batch = HookCostLines.Parse(lines);
                sessions++;
                skipped = skipped.Plus(batch.Skips);
                records.AddRange(batch.Records.Where(r => InWindow(r, from)));
            }
        }

        var checkedNow = await budgets.Run(cancellationToken).ConfigureAwait(false);
        if (checkedNow.IsError)
        {
            return checkedNow.Error;
        }

        var rows = HookCostStats.Rows(records);
        return new HookCostsResponse(sessions, records.Count, skipped, request.Top is { } top ? [.. rows.Take(top)] : rows, checkedNow.Value.Over, checkedNow.Value.Notices);
    }

    private static bool Wanted(HookCostFile file, string? session, DateTimeOffset? from) =>
        (session is null || string.Equals(file.Session, session, StringComparison.Ordinal)) && (from is null || file.Modified >= from);

    // A record with no time (a bash with no clock) stays in: its file was written inside the window. HookCostLines leaves out a
    // record whose ts is no date, so FromUnixTimeSeconds never throws here.
    private static bool InWindow(HookCostRecord record, DateTimeOffset? from) =>
        from is null || record.Ts is not { } ts || DateTimeOffset.FromUnixTimeSeconds(ts) >= from;
}
