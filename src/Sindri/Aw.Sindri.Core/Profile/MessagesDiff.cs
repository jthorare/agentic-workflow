using System.Globalization;

namespace Aw.Sindri.Core.Profile;

/// <summary>The 'messages:' key paths a profile sets, for the profile diff. An absent key has no path, so adding one shows as a change; a list is one value, its entries joined by ", ".</summary>
internal static class MessagesDiff
{
    internal static IEnumerable<(string Key, string Value)> Keys(MessagesSettings? m)
    {
        if (m is null)
        {
            return [];
        }

        (string Key, string? Value)[] all = [.. Head(m), .. Tail(m)];
        return all.Where(static k => k.Value is not null).Select(static k => (k.Key, k.Value ?? string.Empty));
    }

    // The keys in their order, in two halves so each stays under the complexity limit (CA1502).
    private static (string Key, string? Value)[] Head(MessagesSettings m) =>
    [
        ("messages.sync", m.Sync),
        ("messages.backfill.days", Number(m.Backfill?.Days)),
        ("messages.keywords", List(m.Keywords)),
        ("messages.requestPhrases", List(m.RequestPhrases)),
        ("messages.sendKey", m.SendKey),
        ("messages.syncReadToSlack", m.SyncReadToSlack),
        ("messages.retain.days", Number(m.Retain?.Days)),
        ("messages.connect.store", m.Connect?.Store),
        ("messages.gist", m.Gist),
    ];

    private static (string Key, string? Value)[] Tail(MessagesSettings m) =>
    [
        ("messages.model.allow", List(m.Model?.Allow)),
        ("messages.notify.rules", m.Notify?.Rules?.GetRawText()),
        ("messages.notify.preview", m.Notify?.Preview),
        ("messages.confirmAboveMembers", Number(m.ConfirmAboveMembers)),
        ("messages.away.hours", Number(m.Away?.Hours)),
        ("messages.send.dailyCap", Number(m.Send?.DailyCap)),
        ("messages.send.dailyCapWorkspace", Number(m.Send?.DailyCapWorkspace)),
        ("messages.files.cacheMb", Number(m.Files?.CacheMb)),
    ];

    private static string? Number(int? value) => value?.ToString(CultureInfo.InvariantCulture);

    private static string? List(IReadOnlyList<string>? list) => list is null ? null : string.Join(", ", list);
}
