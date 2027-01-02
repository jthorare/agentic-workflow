using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>How a card's link names what it points at (issue 5247): '&lt;kind&gt;:&lt;ref&gt;', the one text the history view indexes, so "which card holds this PR" is one lookup.</summary>
public static class BoardCardTarget
{
    /// <summary>The longest reference.</summary>
    public const int MaxRef = 300;

    /// <summary>The kind word of a <see cref="BoardCardLinkKind.Source"/> target.</summary>
    public const string SourceWord = "source";

    /// <summary>The target of a Linear issue a card stands for.</summary>
    /// <param name="issue">The issue's uuid.</param>
    /// <returns>'source:' and the uuid.</returns>
    public static string OfSource(string issue) => SourceWord + ":" + issue;

    /// <summary>The target of a link.</summary>
    /// <param name="kind">What is linked.</param>
    /// <param name="reference">The reference as the caller wrote it.</param>
    /// <returns>
    /// The target ('pr:owner/name#42', the repo in lower case; any other kind keeps its reference with the outer spaces dropped); null when the reference is empty, longer than
    /// <see cref="MaxRef"/>, holds a control character, or is not a PR name for a PR.
    /// </returns>
    public static string? Of(BoardCardLinkKind kind, string? reference)
    {
        var text = reference?.Trim();
        if (text is not { Length: > 0 and <= MaxRef } || text.Any(char.IsControl))
        {
            return null;
        }

        if (kind != BoardCardLinkKind.Pr)
        {
            return Word(kind) + ":" + text;
        }

        return BoardPr.TryParse(text, out var repo, out var number) ? Word(kind) + ":" + BoardPr.Format(repo, number) : null;
    }

    /// <summary>The target of a PR the card is bound to.</summary>
    /// <param name="pr">The PR, 'owner/name#42'.</param>
    /// <returns>Its target; a name that is not a PR name is kept as written.</returns>
    public static string OfPr(string pr) => Of(BoardCardLinkKind.Pr, pr) ?? ("pr:" + pr);

    /// <summary>The reference inside <paramref name="target"/>.</summary>
    /// <param name="target">A target.</param>
    /// <returns>What follows the kind.</returns>
    public static string Reference(string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return target[(target.IndexOf(':', StringComparison.Ordinal) + 1)..];
    }

    /// <summary>The kind word of <paramref name="target"/>: 'pr', 'run', 'session', 'branch' or 'evidence'.</summary>
    /// <param name="target">A target.</param>
    /// <returns>What precedes the first ':'.</returns>
    public static string Kind(string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var colon = target.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? string.Empty : target[..colon];
    }

    private static string Word(BoardCardLinkKind kind) => kind switch
    {
        BoardCardLinkKind.Pr => "pr",
        BoardCardLinkKind.Run => "run",
        BoardCardLinkKind.Session => "session",
        BoardCardLinkKind.Branch => "branch",
        BoardCardLinkKind.Evidence => "evidence",
        BoardCardLinkKind.Source => SourceWord,
        _ => "evidence",
    };
}
