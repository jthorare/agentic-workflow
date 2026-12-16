using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>The 'boards.prSync:' block (D14): the open PRs a board shows beside its cards.</summary>
/// <param name="Filter">'mine' (the default): PRs by 'review.login' or one of <paramref name="Authors"/>, and PRs a tracked worktree or session is bound to; 'all': every open PR of the synced repos.</param>
/// <param name="Authors">More GitHub logins whose PRs count as mine (a bot account, a second login).</param>
/// <param name="StaleHours">Hours without activity before an open PR counts as stale; default 24.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BoardPrSyncSettings(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BoardPrFilter? Filter = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Authors = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? StaleHours = null)
{
    /// <summary>The stale threshold when the profile names none.</summary>
    public const int DefaultStaleHours = 24;

    /// <summary>How long a PR may sit without activity before it counts as stale: <see cref="StaleHours"/> when it is positive, else 24 hours.</summary>
    [JsonIgnore]
    public TimeSpan Stale => TimeSpan.FromHours(StaleHours is > 0 and var h ? h : DefaultStaleHours);
}
