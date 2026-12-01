using System.Globalization;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Messages;

namespace Aw.Sindri.Features.CollectMessagesHome;

/// <summary>
/// The pure rules of the Messages Home rows (messages spec §9.2, Home spec §3.2): which Needs reply rows raise one, its kind, and its title and facts, which
/// name the sender and the place only. A row holds no message text, because home.row.raised carries it into the ledger (W18).
/// </summary>
internal static class MessagesHomeRows
{
    /// <summary>The source name of every row the collector raises.</summary>
    internal const string Source = "messages";

    // Home spec §4.2: the default reason weight of a mention and a DM
    private const int Weight = 4;

    /// <summary>The row's kind, or null when the thread raises no row: only class 3 and 2 do (class 1 waits on Home's non-notifying kinds).</summary>
    /// <param name="row">A Needs reply row, classed.</param>
    /// <returns>`dm` for a DM or group DM, `mention` for a channel thread, or null.</returns>
    internal static HomeKind? KindOf(ThreadRow row) =>
        row.Class is not (MessageClass.DirectQuestion or MessageClass.ReviewAsk) ? null
        : row.Kind is ConversationKind.Dm or ConversationKind.Mpim ? HomeKind.Dm
        : HomeKind.Mention;

    /// <summary>Where the message is, in the words a title uses: "DM", "group DM" or "#harbor".</summary>
    /// <param name="kind">The conversation's kind.</param>
    /// <param name="name">The conversation's name, or null when the store has none.</param>
    /// <returns>The place.</returns>
    internal static string Place(ConversationKind kind, string? name) => kind switch
    {
        ConversationKind.Dm => "DM",
        ConversationKind.Mpim => "group DM",
        ConversationKind.Channel or ConversationKind.Private => "#" + (name ?? "channel"),
        _ => "#" + (name ?? "channel"),
    };

    /// <summary>
    /// The row the collector raises for <paramref name="row"/>, at the first version of a new episode: the newest message's time in whole seconds. A clear
    /// deletes the row, so a later episode can't count on from the old version; starting each episode at its own message time keeps every Home write's key
    /// ('&lt;type&gt;:&lt;rowId&gt;:v&lt;version&gt;', which M1h's Done and snooze use at version + 1) unique across episodes.
    /// </summary>
    /// <param name="row">The Needs reply row.</param>
    /// <param name="kind">Its Home kind.</param>
    /// <param name="who">The sender's display name (or user id) and the place.</param>
    /// <param name="now">When the collector read the store.</param>
    /// <returns>The Home row.</returns>
    internal static HomeRow Raise(ThreadRow row, HomeKind kind, (string Sender, string Place) who, DateTimeOffset now) =>
        new(HomeRowId.From(row.Key), Version: Since(row.Newest).ToUnixTimeSeconds(), kind, HomeGroup.NeedsYou, $"{who.Sender}, {who.Place}",
            [new HomeFact(HomeFactKind.Why, kind == HomeKind.Dm ? "DM" : "mention"), new HomeFact(HomeFactKind.Ref, who.Place), new HomeFact(HomeFactKind.From, who.Sender)],
            WaitsOn: "you", Since(row.Newest), new HomeRank(Blocks: 0, Weight, SinceRank: 0, Position: 0), BlocksList: [], Links: [], HomeState.Open,
            SnoozeUntil: null, DoneAt: null, Actions: [], new HomeSource(Source, now, MessagesConnection.Name));

    /// <summary>When a Slack ts was written: its whole seconds.</summary>
    /// <param name="ts">The ts.</param>
    /// <returns>The time.</returns>
    internal static DateTimeOffset Since(MessageTs ts)
    {
        var dot = ts.Value.IndexOf('.', StringComparison.Ordinal);
        var seconds = long.Parse(dot < 0 ? ts.Value : ts.Value[..dot], NumberStyles.None, CultureInfo.InvariantCulture);
        return DateTimeOffset.FromUnixTimeSeconds(seconds);
    }
}
