using System.Globalization;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Home;

/// <summary>
/// When two raised rows are the same decision (issue 5250): they are when their keys are equal, and a key is built only from stable facts of the thing that waits,
/// never from a title or a question's wording. The same key from three surfaces is one Home row that lists the three; two blockers on one pull request have two keys
/// and stay two rows.
/// </summary>
public static class HomeDecisionIdentity
{
    /// <summary>The source part of a decision row's id.</summary>
    public const string RowPrefix = "need:";

    /// <summary>A question a workflow run's node asks: 'run:&lt;run&gt;/&lt;node&gt;' and '/&lt;item&gt;' inside a loop. The question's version is a fact, not part of the key.</summary>
    /// <param name="run">The run's id.</param>
    /// <param name="node">The node's id.</param>
    /// <param name="item">The item's position inside a loop, or null.</param>
    /// <returns>The key.</returns>
    public static string RunNode(string run, string node, int? item = null) =>
        item is { } at ? string.Create(CultureInfo.InvariantCulture, $"run:{run}/{node}/{at}") : $"run:{run}/{node}";

    /// <summary>An agent launch that waits on the owner: 'launch:&lt;launch id&gt;'. The turn it stopped on is a fact.</summary>
    /// <param name="launch">The launch's id.</param>
    /// <returns>The key.</returns>
    public static string Launch(string launch) => "launch:" + launch;

    /// <summary>One blocker on one pull request: 'pr:&lt;owner/name&gt;#&lt;number&gt;/&lt;blocker&gt;', the repository in lower case. The head commit is a fact.</summary>
    /// <param name="repo">owner/name.</param>
    /// <param name="number">The pull request's number.</param>
    /// <param name="blocker">The blocker's fixed word ('review-requested', 'new-commits', 'ready-merge', 'ci-failing', 'conflicts').</param>
    /// <returns>The key.</returns>
    public static string PullRequest(string repo, int number, string blocker)
    {
        ArgumentNullException.ThrowIfNull(repo);
        return string.Create(CultureInfo.InvariantCulture, $"pr:{repo.ToLowerInvariant()}#{number}/{blocker}");
    }

    /// <summary>A question a lane asked the owner through aw-meta: 'meta:&lt;team&gt;/q&lt;number&gt;'.</summary>
    /// <param name="team">The name of the team the question was read from.</param>
    /// <param name="number">The question's number.</param>
    /// <returns>The key.</returns>
    public static string MetaQuestion(string team, int number) =>
        string.Create(CultureInfo.InvariantCulture, $"{MetaTeam(team)}q{number}");

    /// <summary>A health alert aw-meta's event log holds open: 'meta:&lt;team&gt;/alert:&lt;id&gt;' (a lane that is down, a session stuck at an escalated problem). The event's id is a fact, not part of the key.</summary>
    /// <param name="team">The name of the team the alert was read from.</param>
    /// <param name="alert">The alert's stable name, such as 'lane-down:api'.</param>
    /// <returns>The key.</returns>
    public static string MetaAlert(string team, string alert) => $"{MetaTeam(team)}alert:{alert}";

    /// <summary>What the key of every question of one aw-meta team starts with: 'meta:&lt;team&gt;/'.</summary>
    /// <param name="team">The team's name.</param>
    /// <returns>The prefix.</returns>
    public static string MetaTeam(string team)
    {
        ArgumentException.ThrowIfNullOrEmpty(team);
        return $"meta:{team}/";
    }

    /// <summary>The team named in the key of an aw-meta question.</summary>
    /// <param name="key">Any decision's key.</param>
    /// <returns>The name; null for the key of another kind of decision.</returns>
    public static string? MetaTeamOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.Split('/') is [var head, _] && head.StartsWith("meta:", StringComparison.Ordinal) ? head["meta:".Length..] : null;
    }

    /// <summary>Whether two keys name the same decision.</summary>
    /// <param name="left">One key.</param>
    /// <param name="right">The other.</param>
    /// <returns>True when they are equal, compared ordinally.</returns>
    public static bool Same(string left, string right) => string.Equals(left, right, StringComparison.Ordinal);

    /// <summary>The Home row id of the decision under <paramref name="key"/>: 'need:&lt;key&gt;'. It never changes while the decision lives, whichever surface reported it first.</summary>
    /// <param name="key">The key.</param>
    /// <param name="id">The row id.</param>
    /// <returns>False when the key can't be part of a row id (a space in it, or too long).</returns>
    public static bool TryRowId(string key, out HomeRowId id) => HomeRowId.TryFrom(RowPrefix + key, out id);
}
