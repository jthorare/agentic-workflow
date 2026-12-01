using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.CollectMessagesHome;

/// <summary>
/// The Messages Home collector (messages spec §9.2, M1i; Home spec §3.2, §3.3): one `dm` or `mention` row per Needs reply thread of class 3 or 2, raised once
/// per episode under the Messages row key as its Home row id (the id M1h's Done and snooze write to), and cleared when the thread leaves Needs reply. An episode ends at the clear; a row the owner snoozed, muted or marked Done stays as Home keeps
/// it while its thread is still in Needs reply. Titles name the sender and the place only. No `thread-about` edges yet (X2).
/// </summary>
/// <param name="store">messages.db.</param>
/// <param name="home">The Home view: the rows this collector raised before.</param>
/// <param name="ledger">Where the home.row.* events go.</param>
/// <param name="events">Builds the ledger entries.</param>
internal sealed class CollectMessagesHomeService(IMessagesStore store, IHomeViewReader home, ILedgerStore ledger, EventFactory events) : IService<CollectMessagesHomeRequest, CollectMessagesHomeResponse>
{
    private static readonly string[] _requestPhrases = [];
    private static readonly HomeState[] _anyState = [HomeState.Open, HomeState.Snoozed, HomeState.Done, HomeState.Muted];

    public async ValueTask<Result<CollectMessagesHomeResponse>> Handle(CollectMessagesHomeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var wanted = await Wanted(cancellationToken).ConfigureAwait(false);
        if (wanted.IsError)
        {
            return wanted.Error;
        }

        var held = await Held(cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        var raised = await RaiseNew(wanted.Value, held.Value, request, cancellationToken).ConfigureAwait(false);
        if (raised.IsError)
        {
            return raised.Error;
        }

        var cleared = await ClearGone(wanted.Value, held.Value, request, cancellationToken).ConfigureAwait(false);
        if (cleared.IsError)
        {
            return cleared.Error;
        }

        var tray = HomeTray.Count(held.Value.Values.Where(r => wanted.Value.ContainsKey(r.Id.Value))) + raised.Value;
        return new CollectMessagesHomeResponse(raised.Value, cleared.Value, tray);
    }

    // the Needs reply rows that raise a Home row, by row key, with their kind
    private async ValueTask<Result<Dictionary<string, (ThreadRow Row, HomeKind Kind)>>> Wanted(CancellationToken cancellationToken)
    {
        var rows = await store.Rows(MessageList.NeedsReply, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var wanted = new Dictionary<string, (ThreadRow Row, HomeKind Kind)>(StringComparer.Ordinal);
        foreach (var row in rows.Value.Select(static r => r with { Class = MessageTriage.Classify(r, _requestPhrases) }).Where(MessageTriage.InRelease1NeedsReply))
        {
            if (MessagesHomeRows.KindOf(row) is { } kind)
            {
                wanted[row.Key] = (row, kind);
            }
        }

        return wanted;
    }

    // every row of the Home view this collector raised, in any state, by id
    private async ValueTask<Result<Dictionary<string, HomeRow>>> Held(CancellationToken cancellationToken)
    {
        var held = new Dictionary<string, HomeRow>(StringComparer.Ordinal);
        string? after = null;
        do
        {
            var page = await home.List(new HomeQuery(Group: null, _anyState, after, HomePaging.MaxLimit), cancellationToken).ConfigureAwait(false);
            if (page.IsError)
            {
                return page.Error;
            }

            foreach (var row in page.Value.Rows.Where(static r => string.Equals(r.Source.Name, MessagesHomeRows.Source, StringComparison.Ordinal)))
            {
                held[row.Id.Value] = row;
            }

            after = page.Value.Cursor;
        }
        while (after is not null);

        return held;
    }

    private async ValueTask<Result<int>> RaiseNew(Dictionary<string, (ThreadRow Row, HomeKind Kind)> wanted, Dictionary<string, HomeRow> held, CollectMessagesHomeRequest request, CancellationToken cancellationToken)
    {
        var fresh = wanted.Values.Where(w => !held.ContainsKey(w.Row.Key)).ToList();
        if (fresh.Count == 0)
        {
            return 0;
        }

        var places = await store.Conversations(cancellationToken).ConfigureAwait(false);
        if (places.IsError)
        {
            return places.Error;
        }

        foreach (var (row, kind) in fresh)
        {
            var sender = await Sender(row, cancellationToken).ConfigureAwait(false);
            if (sender.IsError)
            {
                return sender.Error;
            }

            var name = places.Value.FirstOrDefault(c => string.Equals(c.Conversation, row.Conversation, StringComparison.Ordinal))?.Name;
            var raise = MessagesHomeRows.Raise(row, kind, (sender.Value, MessagesHomeRows.Place(row.Kind, name)), request.Now);

            // the catalog's key shape; each episode's first version is its own message time (MessagesHomeRows.Raise), so a later episode never repeats a key
            var key = string.Create(CultureInfo.InvariantCulture, $"{EventTypes.HomeRowRaised}:{raise.Id.Value}:v{raise.Version}");
            var appended = await ledger.Append(events.Entry(EventTypes.HomeRowRaised, new HomeRowRaised(raise, []), key), request.Grant, cancellationToken).ConfigureAwait(false);
            if (appended.IsError)
            {
                return appended.Error;
            }
        }

        return fresh.Count;
    }

    private async ValueTask<Result<int>> ClearGone(Dictionary<string, (ThreadRow Row, HomeKind Kind)> wanted, Dictionary<string, HomeRow> held, CollectMessagesHomeRequest request, CancellationToken cancellationToken)
    {
        var gone = held.Values.Where(r => !wanted.ContainsKey(r.Id.Value)).ToList();
        foreach (var row in gone)
        {
            var key = string.Create(CultureInfo.InvariantCulture, $"{EventTypes.HomeRowCleared}:{row.Id.Value}:{request.Now.ToUnixTimeMilliseconds()}");
            var appended = await ledger.Append(events.Entry(EventTypes.HomeRowCleared, new HomeRowCleared(row.Id), key), request.Grant, cancellationToken).ConfigureAwait(false);
            if (appended.IsError)
            {
                return appended.Error;
            }
        }

        return gone.Count;
    }

    // the newest message's author: the thread's last line, or a DM's newest line; its display name when the users table has one
    private async ValueTask<Result<string>> Sender(ThreadRow row, CancellationToken cancellationToken)
    {
        MessageLine? newest;
        if (row.Thread is { } thread)
        {
            var read = await store.Thread(row.Conversation, thread, cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            newest = read.Value.Replies.Count > 0 ? read.Value.Replies[^1] : read.Value.Root;
        }
        else
        {
            var window = await store.Window(row.Conversation, before: null, after: null, limit: 1, cancellationToken).ConfigureAwait(false);
            if (window.IsError)
            {
                return window.Error;
            }

            newest = window.Value.Lines.Count > 0 ? window.Value.Lines[^1] : null;
        }

        return newest is null ? "Someone" : newest.AuthorName ?? newest.Author;
    }
}
