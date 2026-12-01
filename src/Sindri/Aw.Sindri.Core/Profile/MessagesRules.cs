using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Core.Profile;

/// <summary>
/// The checks of the 'messages:' block (messages spec §8.5): each word key takes one of its words, each number its range, each list a bounded number of short
/// entries. A bad value is SND-MSG-029 with the key path. The ranges are agent defaults (M1d); the spec gives the defaults only.
/// </summary>
public static class MessagesRules
{
    private const int MaxListEntries = 200;
    private const int MaxEntryLength = 100;
    private const int DefaultRetainDays = 30;

    private static readonly string[] _onOff = ["on", "off"];
    private static readonly string[] _sync = ["auto", "poll"];
    private static readonly string[] _sendKey = ["ctrl-enter", "enter"];
    private static readonly string[] _gist = ["plain", "model"];

    /// <summary>Checks the profile's 'messages' block.</summary>
    /// <param name="profile">The profile.</param>
    /// <returns>The problem, or null when the block is absent or good.</returns>
    public static Error? Check(SindriProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return profile.Messages is { } m ? Words(m) ?? Numbers(m) ?? Lists(m) : null;
    }

    private static Error? Words(MessagesSettings m) =>
        Word("messages.sync", m.Sync, _sync)
        ?? Word("messages.sendKey", m.SendKey, _sendKey)
        ?? Word("messages.syncReadToSlack", m.SyncReadToSlack, _onOff)
        ?? Word("messages.connect.store", m.Connect?.Store, _onOff)
        ?? Word("messages.gist", m.Gist, _gist)
        ?? Word("messages.notify.preview", m.Notify?.Preview, _onOff);

    // The number keys, in three groups so each stays under the complexity limit (CA1502); the first error wins, in key order.
    private static Error? Numbers(MessagesSettings m) => Days(m) ?? Limits(m) ?? Sends(m);

    private static Error? Days(MessagesSettings m)
    {
        var retain = m.Retain?.Days ?? DefaultRetainDays;
        return Range("messages.retain.days", m.Retain?.Days, 1, 365)
            ?? Range("messages.backfill.days", m.Backfill?.Days, 0, retain, "it never reaches past messages.retain.days");
    }

    private static Error? Limits(MessagesSettings m) =>
        Range("messages.confirmAboveMembers", m.ConfirmAboveMembers, 2, 100_000)
        ?? Range("messages.away.hours", m.Away?.Hours, 1, 168);

    private static Error? Sends(MessagesSettings m) =>
        Range("messages.send.dailyCap", m.Send?.DailyCap, 0, 1000)
        ?? Range("messages.send.dailyCapWorkspace", m.Send?.DailyCapWorkspace, m.Send?.DailyCap ?? 0, 1000, "it is never below messages.send.dailyCap")
        ?? Range("messages.files.cacheMb", m.Files?.CacheMb, 0, 102_400);

    private static Error? Lists(MessagesSettings m) =>
        Entries("messages.keywords", m.Keywords)
        ?? Entries("messages.requestPhrases", m.RequestPhrases)
        ?? Entries("messages.model.allow", m.Model?.Allow)
        ?? Channels(m.Model?.Allow);

    private static Error? Word(string key, string? value, string[] allowed) =>
        value is null || allowed.Contains(value, StringComparer.Ordinal)
            ? null
            : Invalid(key, $"is '{Shown(value)}'; it takes {string.Join(" or ", allowed)}");

    private static Error? Range(string key, int? value, int min, int max, string? why = null) =>
        value is not { } v || (v >= min && v <= max)
            ? null
            : Invalid(key, string.Create(CultureInfo.InvariantCulture, $"is {v}; it takes {min} to {max}{(why is null ? string.Empty : "; " + why)}"));

    private static Error? Entries(string key, IReadOnlyList<string>? list)
    {
        if (list is null)
        {
            return null;
        }

        if (list.Count > MaxListEntries)
        {
            return Invalid(key, string.Create(CultureInfo.InvariantCulture, $"has {list.Count} entries; it takes at most {MaxListEntries}"));
        }

        var at = list.ToList().FindIndex(static e => string.IsNullOrWhiteSpace(e) || e.Length > MaxEntryLength);
        return at < 0 ? null : Invalid(string.Create(CultureInfo.InvariantCulture, $"{key}[{at}]"), string.Create(CultureInfo.InvariantCulture, $"is empty or over {MaxEntryLength} characters"));
    }

    // A Slack channel id: C (public) or G (private), then 2 to 20 capital letters or digits. A DM ('D…') is never allowed (§11).
    private static Error? Channels(IReadOnlyList<string>? allow)
    {
        var at = allow?.ToList().FindIndex(static id => !IsChannelId(id)) ?? -1;
        return at < 0 ? null : Invalid(string.Create(CultureInfo.InvariantCulture, $"messages.model.allow[{at}]"), "is not a channel id (C… or G…); a model never reads a DM or a group DM");
    }

    private static bool IsChannelId(string id) =>
        id.Length is >= 3 and <= 21 && id[0] is 'C' or 'G' && id.Skip(1).All(static c => c is (>= 'A' and <= 'Z') or (>= '0' and <= '9'));

    private static Error Invalid(string key, string what) =>
        SindriErrors.MessagesProfileInvalid.With($"{key} {what} (fix: edit the profile file, then sindri profile validate)");

    // A value as the error shows it: at most 40 characters, so a pasted secret in the wrong key is not echoed whole.
    private static string Shown(string value) => value.Length <= 40 ? value : value[..40] + "…";
}
