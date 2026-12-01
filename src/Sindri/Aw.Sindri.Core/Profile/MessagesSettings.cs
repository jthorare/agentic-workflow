using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>
/// The profile's top-level 'messages:' block (messages spec §8.5). Every key is optional and falls back to its default; <see cref="MessagesRules"/> refuses a value out of
/// range with SND-MSG-029 and the key path. Left out of the canonical JSON when absent, so a profile without it keeps its hash. The lists (keywords, requestPhrases,
/// notify.rules, model.allow) are edited in the profile file: 'sindri profile set' takes scalars only.
/// </summary>
/// <param name="Sync">How Messages reads Slack: 'auto' (default) or 'poll'; Release 3 adds 'socket'.</param>
/// <param name="Backfill">How far back a backfill reads.</param>
/// <param name="Keywords">Words that raise a message as mine.</param>
/// <param name="RequestPhrases">Phrases that make a message a direct question.</param>
/// <param name="SendKey">The key that sends: 'ctrl-enter' (default) or 'enter'.</param>
/// <param name="SyncReadToSlack">'on' copies the read pointer to Slack; default 'off'.</param>
/// <param name="Retain">How long message text is kept.</param>
/// <param name="Connect">Slack Connect text.</param>
/// <param name="Gist">How a thread's gist is made: 'plain' (default) or 'model'.</param>
/// <param name="Model">The starred channels a model may read.</param>
/// <param name="Notify">Notification rules and previews (Release 2).</param>
/// <param name="ConfirmAboveMembers">A send to a conversation with more members than this asks first; default 25.</param>
/// <param name="Away">When the owner counts as away.</param>
/// <param name="Send">The daily caps on workflow sends.</param>
/// <param name="Files">The file cache (Release 3).</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MessagesSettings(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Sync = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MessagesDaysSettings? Backfill = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Keywords = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? RequestPhrases = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SendKey = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SyncReadToSlack = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MessagesDaysSettings? Retain = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MessagesConnectSettings? Connect = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Gist = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MessagesModelSettings? Model = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MessagesNotifySettings? Notify = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ConfirmAboveMembers = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MessagesAwaySettings? Away = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MessagesSendSettings? Send = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MessagesFilesSettings? Files = null);
