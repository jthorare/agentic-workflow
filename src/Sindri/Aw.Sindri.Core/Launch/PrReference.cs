using System.Globalization;
using System.Text.RegularExpressions;
using Aw.Kernel;

namespace Aw.Sindri.Core.Launch;

/// <summary>
/// The 'pr' input of a skill block (review, address-review, pr-champion): a PR number, 'owner/repo#N' or a github.com pull request link. The host fetches the PR head into the run's own refs before the launch, so the session reads the PR locally with no token and no network
/// (skill flows spec §3.1, owner pick 2026-11-05).
/// </summary>
public static partial class PrReference
{
    private static readonly string[] _protectedBranches = ["main", "master", "HEAD"];
    private static readonly string[] _forbiddenPrefixes = ["refs/", "heads/", "remotes/", "tags/", "origin/"];

    /// <summary>The input key that names the PR.</summary>
    public const string InputKey = "pr";

    /// <summary>The environment variable that names the fetched branch for the session.</summary>
    public const string BranchVariable = "AW_SINDRI_PR_REF";

    /// <summary>The environment variable that names the PR's head branch on origin (for PR-scoped skills pushing fixes).</summary>
    public const string HeadBranchVariable = "AW_SINDRI_PR_BRANCH";

    /// <summary>The PR number in <paramref name="input"/>: '42', '#42', 'owner/repo#42' or 'https://github.com/owner/name/pull/42' (with or without a trailing path, query or fragment).</summary>
    /// <param name="input">The input's value.</param>
    /// <returns>The number, or SND-SKILL-006.</returns>
    public static Result<int> Number(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var text = Unwrap(input);
        var match = Shape.Match(text);
        return match.Success && int.TryParse(match.Groups["n"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number
            : SindriErrors.SkillPrInputInvalid.With($"'{input}' isn't a PR number, owner/repo#n or a github.com/<owner>/<repo>/pull/<n> link (fix: give 42, owner/repo#42 or the PR's link)");
    }

    /// <summary>Builds a canonical pull request URL. A supplied checkout scopes bare numbers and must match qualified inputs.</summary>
    /// <param name="input">The PR input: '42', '#42', 'owner/repo#42' or a github.com pull URL.</param>
    /// <param name="host">The checkout's forge host (e.g. 'github.com').</param>
    /// <param name="owner">The checkout's forge owner.</param>
    /// <param name="name">The checkout's repository name.</param>
    /// <returns>The canonical pull URL, or null for an invalid input, incomplete checkout or repository mismatch.</returns>
    public static string? PullLink(string input, string? host = null, string? owner = null, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        var text = Unwrap(input);
        var match = Shape.Match(text);
        if (!match.Success || !int.TryParse(match.Groups["n"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0)
        {
            return null;
        }

        if (match.Groups["owner"].Success && match.Groups["repo"].Success)
        {
            if (!MatchesCheckout(match, host, owner, name))
            {
                return null;
            }

            return string.Create(CultureInfo.InvariantCulture, $"https://github.com/{match.Groups["owner"].Value}/{match.Groups["repo"].Value}/pull/{number}");
        }

        return !string.IsNullOrWhiteSpace(host) && !string.IsNullOrWhiteSpace(owner) && !string.IsNullOrWhiteSpace(name)
            ? string.Create(CultureInfo.InvariantCulture, $"https://{host}/{owner}/{name}/pull/{number}")
            : null;
    }

    /// <summary>Extracts 'owner/repo' from a pull request URL, or null when <paramref name="pullLink"/> is not a pull URL.</summary>
    /// <param name="pullLink">The pull request URL.</param>
    /// <returns>'owner/repo', or null.</returns>
    public static string? OwnerRepoOf(string pullLink)
    {
        ArgumentNullException.ThrowIfNull(pullLink);
        var match = PullUrlShape.Match(Unwrap(pullLink));
        return match.Success ? $"{match.Groups["owner"].Value}/{match.Groups["repo"].Value}" : null;
    }

    private static bool MatchesCheckout(Match match, string? host, string? owner, string? name) =>
        (host is null && owner is null && name is null)
        || (string.Equals(host, "github.com", StringComparison.OrdinalIgnoreCase)
            && string.Equals(owner, match.Groups["owner"].Value, StringComparison.OrdinalIgnoreCase)
            && string.Equals(name, match.Groups["repo"].Value, StringComparison.OrdinalIgnoreCase));

    private static string Unwrap(string input)
    {
        var trimmed = input.Trim();
        var fenced = UntrustedFence.Match(trimmed);
        return fenced.Success ? fenced.Groups["inner"].Value.Trim() : trimmed;
    }

    /// <summary>Whether <paramref name="branch"/> is a safe, non-protected PR head branch name that a PR-scoped step may push to.</summary>
    /// <param name="branch">The candidate branch name without 'refs/heads/'.</param>
    /// <param name="baseBranch">Optional PR base branch name to reject as a push target.</param>
    /// <returns>True when the branch is a valid relative branch name and not a protected or base branch.</returns>
    public static bool IsAllowedPushTarget(string? branch, string? baseBranch = null) =>
        !string.IsNullOrWhiteSpace(branch)
        && HasSafeBranchShape(branch)
        && !_protectedBranches.Any(p => string.Equals(branch, p, StringComparison.OrdinalIgnoreCase))
        && (string.IsNullOrWhiteSpace(baseBranch) || !string.Equals(branch, baseBranch.Trim(), StringComparison.OrdinalIgnoreCase));

    private static bool HasSafeBranchShape(string branch) =>
        branch.Length <= 200
        && branch[0] is not ('-' or '/' or '.')
        && branch[^1] is not ('/' or '.')
        && !branch.EndsWith(".lock", StringComparison.OrdinalIgnoreCase)
        && !_forbiddenPrefixes.Any(p => branch.StartsWith(p, StringComparison.OrdinalIgnoreCase))
        && !_forbiddenSubstrings.Any(s => branch.Contains(s, StringComparison.Ordinal))
        && !branch.Any(IsForbiddenBranchChar);

    private static readonly string[] _forbiddenSubstrings = ["..", "@{", "//"];

    private static bool IsForbiddenBranchChar(char c) =>
        char.IsControl(c) || char.IsWhiteSpace(c) || c is '~' or '^' or ':' or '?' or '*' or '[' or '\\';

    /// <summary>The branch the PR head is fetched to: the run's own namespace plus '/pr' ('sindri/&lt;instance&gt;/&lt;run&gt;/pr'), which the sandbox lets the run write and read.</summary>
    /// <param name="instance">The workflow instance the launch belongs to.</param>
    /// <param name="runNumber">The Step run's number.</param>
    /// <returns>The branch name, without 'refs/heads/'.</returns>
    public static string BranchOf(WorkflowInstanceId instance, int runNumber) => string.Create(CultureInfo.InvariantCulture, $"sindri/{instance.Value}/{runNumber}/pr");

    /// <summary>The branch a graph node run's PR head is fetched to: the node run's own namespace plus '/pr' ('wf/&lt;slug&gt;/&lt;short run&gt;/pr').</summary>
    /// <param name="node">The graph node run.</param>
    /// <returns>The branch name, without 'refs/heads/'.</returns>
    public static string BranchOf(NodeRunAddress node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.RefNamespace + "/pr";
    }

    /// <summary>The fetch refspec: the PR's head on origin to <paramref name="branch"/>, forced, so a second run of the same namespace re-reads a force-pushed PR.</summary>
    /// <param name="number">The PR number.</param>
    /// <param name="branch">The branch from <see cref="BranchOf(WorkflowInstanceId, int)"/> or <see cref="BranchOf(NodeRunAddress)"/>.</param>
    /// <returns>The refspec.</returns>
    public static string Refspec(int number, string branch) => string.Create(CultureInfo.InvariantCulture, $"+refs/pull/{number}/head:refs/heads/{branch}");

    [GeneratedRegex(@"^(?:#?(?<n>\d{1,9})|(?<owner>[A-Za-z0-9_.-]+)/(?<repo>[A-Za-z0-9_.-]+)#(?<n>\d{1,9})|https://github\.com/(?<owner>[A-Za-z0-9_.-]+)/(?<repo>[A-Za-z0-9_.-]+)/pull/(?<n>\d{1,9})(?:[/?#].*)?)\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Shape { get; }

    [GeneratedRegex(@"^https://[^/]+/(?<owner>[A-Za-z0-9_.-]+)/(?<repo>[A-Za-z0-9_.-]+)/pull/\d{1,9}(?:[/?#].*)?\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PullUrlShape { get; }

    [GeneratedRegex(@"^<untrusted\b[^>]*>(?<inner>[^<>]+)</untrusted>\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex UntrustedFence { get; }
}
