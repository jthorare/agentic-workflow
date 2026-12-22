using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace Aw.Sindri.Core.Connections.Polling;

/// <summary>
/// Drops the pull request comments that never need a person or an agent: a bot's "planning" or "on it" ack, an empty bot comment, and everything the known noisy bots post
/// (#5511 PR 1). The rule is by author first. Only a bot login (it ends in '[bot]') can be noise, so a human who quotes "⏳ Planning..." in a review keeps the comment.
/// A bot that reviews code (Copilot, CodeRabbit, Claude) keeps its findings; it loses only an ack-shaped body. Text in the fields is provider text: it is matched, never trusted.
/// </summary>
public static partial class PrWatchEventFilter
{
    private static readonly FrozenSet<string> _noisyBots = new[] { "linear[bot]", "mintlify[bot]", "vercel[bot]", "netlify[bot]", "codecov[bot]" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    // why: anchored at the start of the body, never a substring: a long review that mentions a progress marker is still a review
    [GeneratedRegex(@"^\s*(?:⏳|🔄|⌛)|^\s*(?:planning|working on it|on it|looking into it|thanks?|thank you)\b[\s.!…]*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AckBody { get; }

    /// <summary>Whether a polled event is bot noise that should not wake anything.</summary>
    /// <param name="polled">The event. Only github.pr.comment events can be noise; every other kind is kept.</param>
    /// <returns>True when the event is a bot's ack or a noisy bot's comment.</returns>
    public static bool IsNoise(PolledEvent polled)
    {
        ArgumentNullException.ThrowIfNull(polled);
        return polled.Kind == EventKind.GitHubPrComment
            && polled.Fields.TryGetValue("commenter", out var login)
            && IsNoise(login, polled.Fields.GetValueOrDefault("body"));
    }

    /// <summary>Whether a comment by <paramref name="login"/> with <paramref name="body"/> is noise.</summary>
    /// <param name="login">The author's login.</param>
    /// <param name="body">The comment text.</param>
    /// <returns>True for a bot's noise, false for every human comment and every bot finding.</returns>
    public static bool IsNoise(string? login, string? body)
    {
        if (login is null || !login.EndsWith("[bot]", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return _noisyBots.Contains(login) || string.IsNullOrWhiteSpace(body) || AckBody.IsMatch(body);
    }
}
