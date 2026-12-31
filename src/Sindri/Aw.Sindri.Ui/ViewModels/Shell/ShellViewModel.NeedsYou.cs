using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Contracts.Sessions;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.ViewModels.Queue;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The shell's reading of what needs the human (<see cref="ShellViewModel"/>, continued): one re-read on every event, whatever page is visible.</summary>
internal sealed partial class ShellViewModel
{
    private readonly ISindriApi _api;

    // The list and the catalog the rows were last built from; null once something else put rows there.
    private (NeedsYouList List, CommandList? Catalog)? _shownFrom;

    // One request: a decision row carries its decision. The rows
    // show on a failed read as they were: the attention summary keeps its last list, and the next event tries again.
    // A failed FIRST read says so (a failed line and Retry) instead of leaving the skeleton up.
    private async Task ReadNeedsYou(Uri url, CancellationToken cancellationToken)
    {
        var list = await _api.NeedsYouIfChanged(url, cancellationToken).ConfigureAwait(true);
        if (list.IsError)
        {
            NeedsYou.ReadFailed(Labels.NeedsYouReadFailed);
            return;
        }

        var listed = Health.Catalog.Listed;
        if (_shownFrom is { } shown && ReferenceEquals(shown.List, list.Value) && ReferenceEquals(shown.Catalog, listed))
        {
            NeedsYou.Age();   // unchanged (a 304): the rows stay, only how long they have waited moves on
            Inbox.Age();
            Reattend();   // the tray's rows say their ages
            Notices.Update(_needsYou?.Notices ?? []);
            FollowDecision();   // an open decision's "filed ... ago" moves on too
            return;
        }

        ShowNeedsYou(NeedsYouMapper.Map(list.Value, listed ?? new CommandList([]), CountsFor(Queue)));
        _shownFrom = (list.Value, listed);
    }

    /// <summary>Reads the list again, for the Retry button; does nothing while the API's address is unknown.</summary>
    internal async Task RetryNeedsYou()
    {
        if (Health.ApiUrl() is { } url)
        {
            await ReadNeedsYou(url, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async Task<string> ClearNotices(IReadOnlyList<Aw.Sindri.Contracts.Notices.ShownNotice> shown)
    {
        if (Health.ApiUrl() is not { } url)
        {
            return Labels.NeedsYouReadFailed;
        }

        var cleared = await _api.ClearNotices(url, shown, CancellationToken.None).ConfigureAwait(true);
        await ReadNeedsYou(url, CancellationToken.None).ConfigureAwait(true);
        return cleared.IsError ? cleared.Error.Message : "";
    }

    /// <summary>Opens where a notice points.</summary>
    /// <param name="row">The notice.</param>
    internal void OpenNotice(NoticeRow row)
    {
        if (DeepLink.TryParse(row.Route, out var link))
        {
            Navigate(link);
        }
    }

    /// <summary>Reads the queue again, for the Retry buttons on Queue; does nothing while the API's address is unknown.</summary>
    internal Task RetryQueue() => Health.ApiUrl() is { } url ? ReadQueue(url, CancellationToken.None) : Task.CompletedTask;

    // The queue's read, then Home's and the tray's totals again from its groups. Needs-you is read at the same time (#2775), so
    // its answer may come before the queue's and map the groups of the queue read before: this maps them again once the queue has answered.
    private async Task ReadQueue(Uri url, CancellationToken cancellationToken)
    {
        await Queue.Refresh(url, cancellationToken).ConfigureAwait(true);
        var runs = await _api.RunningRuns(url, cancellationToken).ConfigureAwait(true);
        if (runs.IsSuccess)
        {
            Queue.ShowRuns(runs.Value);
        }

        Recount();
    }

    // Working to idle does not emit an event. Refresh on the heartbeat independently of the queue.
    private async Task ReadBoardAgents(Uri url, CancellationToken cancellationToken)
    {
        var agents = await _api.Sessions(url, new SessionQuery(State: "running"), cancellationToken).ConfigureAwait(true);
        Queue.ShowBoardAgents(agents.IsSuccess ? agents.Value : null);

        Recount();
    }

    // The last needs-you list with the totals the queue shows now; nothing changes when they are the ones it already has.
    private void Recount()
    {
        var counts = CountsFor(Queue);
        if (_needsYou is not { } feed || feed.Counts == counts)
        {
            return;
        }

        _needsYou = feed with { Counts = counts };
        UpdateNeedsYou();
        Reattend();
    }

    // Home's other totals are the queue's groups as the queue view shows them now; ReadQueue maps them again when the queue answers later.
    private static HomeCounts CountsFor(QueueViewModel queue)
    {
        int Of(string group) => queue.Groups.Where(g => string.Equals(g.Group, group, StringComparison.Ordinal)).Sum(g => g.Count);
        return new HomeCounts(Running: Of(NeedsYouKinds.Running) + queue.RunCount, WithYou: Of(NeedsYouKinds.WithYou), Queued: Of(NeedsYouKinds.Queued));
    }
}
