using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Aw.Forge.Core.Pulls;
using Aw.Forge.Core.Refs;

namespace Aw.Forge.Infrastructure.GitHub;

/// <summary>What one strict reading assembled, and the pure mapping from GitHub's JSON to the observation's records.</summary>
internal sealed record ObservationParts(
    ObservedTarget Target,
    IReadOnlyList<ObservedThread> Threads,
    IReadOnlyList<ObservedReview> Reviews,
    IReadOnlyList<ObservedComment> Comments,
    IReadOnlyList<ObservedCheck> Checks,
    RequiredChecks Required,
    ObservationCounts Counts)
{
    internal static ObservationParts Empty(ForgeRef pull) =>
        new(new ObservedTarget(0, pull.Host, pull.Owner, pull.Repo, pull.Number, string.Empty, string.Empty, MergeBase: null, string.Empty, PullStatus.Open, Draft: false, Mergeable: null), [], [], [], [], new RequiredChecks(Known: false, []), new ObservationCounts(0, 0, ThreadTotal: null, 0, 0, 0, 0));

    internal static ObservedTarget Pinned(JsonElement json, ForgeRef pull, string baseTip)
    {
        var head = json.At("head") ?? default;
        var baseBranch = json.At("base") ?? default;
        var status = json.Flag("merged") ? PullStatus.Merged : json.Str("state") == "closed" ? PullStatus.Closed : PullStatus.Open;
        return new ObservedTarget((baseBranch.At("repo") ?? default).Long("id"), pull.Host, pull.Owner, pull.Repo, pull.Number, baseBranch.Str("ref"), baseTip, MergeBase: null, head.Str("sha"), status, json.Flag("draft"), json.NullableFlag("mergeable"));
    }

    internal static ObservedThread Thread(JsonElement root, (bool Resolved, bool Outdated) flag, IReadOnlyList<long> replies)
    {
        var (created, edited) = Times(root);
        var body = root.Str("body");
        int? line = root.Long("line") is > 0 and var now ? (int)now : root.Long("original_line") is > 0 and var original ? (int)original : null;
        return new ObservedThread(root.Long("id"), flag.Resolved, flag.Outdated, OrNull(root.Str("path")), line, OrNull(root.Str("original_commit_id")), Actor(root), created, edited, replies, body, Sha(body), OrNull(root.Str("html_url")));
    }

    internal static ObservedReview Review(JsonElement json)
    {
        var body = json.Str("body");
        return new ObservedReview(json.Long("id"), json.Str("state"), OrNull(json.Str("commit_id")), Actor(json), json.Time("submitted_at"), body, Sha(body), OrNull(json.Str("html_url")));
    }

    internal static ObservedComment Comment(JsonElement json)
    {
        var body = json.Str("body");
        var (created, edited) = Times(json);
        return new ObservedComment(json.Long("id"), Actor(json), created, edited, body, Sha(body), OrNull(json.Str("html_url")));
    }

    internal static ObservedActor Actor(JsonElement json)
    {
        var app = json.At("performed_via_github_app") ?? default;
        long? appId = app.Long("id") > 0 ? app.Long("id") : null;
        var appSlug = OrNull(app.Str("slug"));
        if (json.At("user") is not { } user || user.Long("id") <= 0)
        {
            return new ObservedActor(0, string.Empty, ActorKind.Missing, appId, appSlug);
        }

        return new ObservedActor(user.Long("id"), user.Str("login"), user.Str("type") == "Bot" ? ActorKind.Bot : ActorKind.User, appId, appSlug);
    }

    /// <summary>A check run on the head, or null when the forge tied it to another commit.</summary>
    internal static ObservedCheck? Run(JsonElement run, string head)
    {
        var sha = run.Str("head_sha");
        if (!string.Equals(sha, head, StringComparison.Ordinal))
        {
            return null;
        }

        var app = run.At("app") ?? default;
        var done = run.Str("status") == "completed";
        return new ObservedCheck(run.Str("name"), IsStatus: false, app.Long("id") > 0 ? app.Long("id") : null, OrNull(app.Str("slug")), done ? run.Str("conclusion") : "pending", sha, done ? run.Time("completed_at") : null);
    }

    // why: the statuses list holds every status ever posted, newest first; the newest per context is the one that counts
    internal static IEnumerable<ObservedCheck> Statuses(IEnumerable<JsonElement> statuses, string head) =>
        statuses.GroupBy(s => s.Str("context"), StringComparer.Ordinal).Select(g => g.First()).Select(status =>
        {
            var state = status.Str("state");
            return new ObservedCheck(status.Str("context"), IsStatus: true, AppId: null, AppSlug: null, state == "error" ? "failure" : state, head, state == "pending" ? null : status.Time("updated_at"));
        });

    internal static string Sha(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>A sha256 over the target and every item, in a fixed order, so the same forge state gives the same digest.</summary>
    internal string Digest()
    {
        var b = new StringBuilder();
        var t = Target;
        Line(b, $"target|{t.RepoId}|{t.Number}|{t.BaseRef}|{t.BaseTip}|{t.MergeBase}|{t.Head}|{t.Status}|{t.Draft}|{t.Mergeable}");
        Threads.ToList().ForEach(x => Line(b, $"thread|{x.RootId}|{x.Resolved}|{x.Outdated}|{x.Author.Id}|{x.EditedAt:O}|{string.Join(',', x.ReplyIds)}|{x.BodyDigest}"));
        Reviews.ToList().ForEach(x => Line(b, $"review|{x.Id}|{x.State}|{x.Commit}|{x.Author.Id}|{x.Author.AppId}|{x.BodyDigest}"));
        Comments.ToList().ForEach(x => Line(b, $"comment|{x.Id}|{x.Author.Id}|{x.Author.AppId}|{x.EditedAt:O}|{x.BodyDigest}"));
        Checks.OrderBy(c => c.Name, StringComparer.Ordinal).ThenBy(c => c.IsStatus).ToList().ForEach(x => Line(b, $"check|{x.Name}|{x.IsStatus}|{x.AppId}|{x.Conclusion}|{x.Sha}"));
        Line(b, $"policy|{Required.Known}");
        Required.Contexts.ToList().ForEach(x => Line(b, $"required|{x.Context}|{x.AppId}|{x.Source}"));
        return Sha(b.ToString());
    }

    private static void Line(StringBuilder b, FormattableString text) => b.Append(text.ToString(CultureInfo.InvariantCulture)).Append('\n');

    private static (DateTimeOffset Created, DateTimeOffset? Edited) Times(JsonElement json)
    {
        var created = json.Time("created_at") ?? DateTimeOffset.MinValue;
        var updated = json.Time("updated_at") ?? created;
        return (created, updated != created ? updated : null);
    }

    private static string? OrNull(string text) => text.Length > 0 ? text : null;
}
