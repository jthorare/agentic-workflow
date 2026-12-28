using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeReads;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.ListHome;

/// <summary>
/// A page of Home rows (home spec §8): one read of the Home view for the open rows (or the snoozed ones), each group in ranked order. A session sees only its repo's rows, and no body of a row with no repo (<see cref="HomeSessionCut"/>); its counts cover what it sees.
/// The page says 'behind' when the views trail the ledger, and names every source that is stale or could not be read (issue 5250), so an empty page is not read as "nothing needs you".
/// A session gets a source's name and state, not its reason, which can hold a path or a tool's own words.
/// </summary>
/// <param name="view">The Home view.</param>
/// <param name="status">How fresh the views are.</param>
/// <param name="callers">The caller; a read needs one.</param>
/// <param name="board">What each source's last read was.</param>
internal sealed class ListHomeService(IHomeViewReader view, IProjectorStatus status, ICallerContextAccessor callers, HomeSourceBoard board) : IService<ListHomeRequest, ListHomeResponse>
{
    public async ValueTask<Result<ListHomeResponse>> Handle(ListHomeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("Home needs a caller");
        }

        HomeState[] states = [request.Snoozed ? HomeState.Snoozed : HomeState.Open];
        var page = await view.List(new HomeQuery(request.Split, states, request.After, request.Limit, HomeSessionCut.ScopeOf(caller), request.Filter is { IsEmpty: false } filter ? filter : null, request.Channel), cancellationToken).ConfigureAwait(false);
        if (page.IsError)
        {
            return page.Error;
        }

        var rows = page.Value.Rows.Select(r => HomeSessionCut.For(caller, r)).ToList();
        var asOf = status.Current.AsOf;
        var owner = caller.Class != CallerClass.Session;
        IReadOnlyList<HomeSourceHealth> sources = [.. board.Current().Select(s => owner ? s : s with { Reason = null })];
        return new ListHomeResponse(asOf, page.Value.Counts, [.. rows.Where(static r => r.Group == HomeGroup.NeedsYou).Select(Served)], [.. rows.Where(static r => r.Group == HomeGroup.Moving).Select(Served)], page.Value.Cursor, Degraded(asOf.LedgerHead - asOf.Cursor, sources)) { Sources = sources };
    }

    private HomeServedRow Served(HomeRow row) => HomeServedRow.Of(row) with { ResetsAt = callers.Current?.Class == CallerClass.Session ? null : board.ResetsAt(row.Id) };

    // What makes the page less than whole: the events the views trail by, then each source that is stale or could not be read (one that is not set up takes nothing from the page).
    private static List<HomeDegraded> Degraded(long behind, IReadOnlyList<HomeSourceHealth> sources)
    {
        var notes = new List<HomeDegraded>();
        if (behind > 0)
        {
            notes.Add(new HomeDegraded("behind", $"{behind.ToString(CultureInfo.InvariantCulture)} event{(behind == 1 ? string.Empty : "s")}"));
        }

        notes.AddRange(sources
            .Where(static s => s.State is HomeSourceState.Stale or HomeSourceState.Unavailable)
            .Select(static s => new HomeDegraded(s.State == HomeSourceState.Stale ? "source-stale" : "source-unavailable", s.Reason is null ? s.Name : $"{s.Name}: {s.Reason}")));
        return notes;
    }
}
