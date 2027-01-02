using System.Text.RegularExpressions;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>Pure title, column, worktree and issue-key helpers for <see cref="BoardLiveSessions"/>.</summary>
internal static partial class BoardLiveSessionMetadata
{
    [GeneratedRegex(@"\b[A-Z]{2,8}-\d+\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex IssueKeyPattern { get; }

    [GeneratedRegex(@"(?<![A-Za-z0-9])#(\d+)\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex GithubIssuePattern { get; }

    internal static string ResolveColumn(IReadOnlyList<string> columns) =>
        columns.FirstOrDefault(static c => string.Equals(c, BoardSessionOnlyCard.InProgress, StringComparison.OrdinalIgnoreCase))
        ?? (columns.Count > 0 ? columns[0] : BoardSessionOnlyCard.InProgress);

    internal static string? WorktreeOf(ObservedSession session, IReadOnlyList<RepoEntry> repos)
    {
        var repoPath = session.Repo is { } repo
            ? repos.FirstOrDefault(r => string.Equals(r.Name, repo.Value, StringComparison.OrdinalIgnoreCase))?.Path
            : null;
        if (SessionRows.Worktree(session.Cwd, repoPath) is { Length: > 0 } relative)
        {
            return relative;
        }

        if (string.IsNullOrWhiteSpace(session.Cwd))
        {
            return null;
        }

        var trimmed = session.Cwd.TrimEnd('/', '\\');
        if (repoPath is not null && string.Equals(trimmed, repoPath.TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var leaf = Path.GetFileName(trimmed);
        return leaf.Length > 0 && !string.Equals(leaf, session.Repo?.Value, StringComparison.OrdinalIgnoreCase) ? leaf : null;
    }

    internal static string? ExtractIssueKey(ObservedSession session, string? worktree) =>
        MatchKey(session.Title)
        ?? MatchKey(worktree)
        ?? MatchKey(session.Lane)
        ?? MatchKey(CwdLeaf(session.Cwd));

    internal static BoardCardRow? MatchCardByIssueKey(IReadOnlyList<BoardCardRow> boardCards, string? parsedKey, ObservedSession session, string? worktree)
    {
        if (parsedKey is not null)
        {
            return boardCards.FirstOrDefault(c => string.Equals(c.IssueKey, parsedKey, StringComparison.OrdinalIgnoreCase));
        }

        // Handle lowercase worktree/branch folder names like "frn-8943-census-cap" matching a stored card's "FRN-8943".
        string?[] sources = [session.Title, worktree, session.Lane, CwdLeaf(session.Cwd)];
        return boardCards.FirstOrDefault(c => c.IssueKey is { Length: > 0 } key && sources.Any(s => ContainsTokenIgnoreCase(s, key)));
    }

    internal static string CleanTitle(ObservedSession session, string? worktree, string? issueKey)
    {
        var raw = !string.IsNullOrWhiteSpace(session.Title) ? session.Title.Trim()
            : !string.IsNullOrWhiteSpace(worktree) ? worktree.Trim()
            : !string.IsNullOrWhiteSpace(session.Lane) ? FormatLane(session.Team, session.Lane)
            : FallbackTitle(session);

        if (issueKey is not null && raw.StartsWith(issueKey, StringComparison.OrdinalIgnoreCase) && raw.Length > issueKey.Length)
        {
            var rest = raw[issueKey.Length..];
            if (!char.IsLetterOrDigit(rest[0]))
            {
                var trimmed = rest.TrimStart(' ', '\t', ':', '-', '\u2013', '\u2014', '\u00b7', '/');
                if (trimmed.Length > 0)
                {
                    return trimmed;
                }
            }
        }

        return raw;
    }

    internal static string BareId(string sessionRef)
    {
        var slash = sessionRef.IndexOf('/', StringComparison.Ordinal);
        return slash >= 0 && slash < sessionRef.Length - 1 ? sessionRef[(slash + 1)..] : sessionRef;
    }

    private static string? MatchKey(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (IssueKeyPattern.Match(text) is { Success: true } linear)
        {
            return linear.Value;
        }

        return GithubIssuePattern.Match(text) is { Success: true } gh ? "GH-" + gh.Groups[1].Value : null;
    }

    private static string FallbackTitle(ObservedSession session)
    {
        var provider = session.Ref.Provider.Value switch
        {
            "claude-code" => "Claude Code",
            "antigravity" => "Antigravity",
            "codex" => "Codex",
            "cursor" => "Cursor",
            var other => other,
        };
        return session.Repo is { Value.Length: > 0 } repo ? $"{provider} · {repo.Value}" : provider;
    }

    private static bool ContainsTokenIgnoreCase(string? text, string token)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var index = 0;
        while ((index = text.IndexOf(token, index, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            var leftOk = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
            var end = index + token.Length;
            var rightOk = end >= text.Length || !char.IsLetterOrDigit(text[end]);
            if (leftOk && rightOk)
            {
                return true;
            }

            index += token.Length;
        }

        return false;
    }

    private static string FormatLane(string? team, string lane) =>
        !string.IsNullOrWhiteSpace(team) ? $"{team.Trim()}/{lane.Trim()}" : lane.Trim();

    private static string? CwdLeaf(string? cwd)
    {
        if (string.IsNullOrWhiteSpace(cwd))
        {
            return null;
        }

        var leaf = Path.GetFileName(cwd.TrimEnd('/', '\\'));
        return leaf.Length > 0 ? leaf : null;
    }
}
