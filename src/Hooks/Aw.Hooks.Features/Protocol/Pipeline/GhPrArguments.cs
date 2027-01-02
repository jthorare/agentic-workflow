using System.Text.RegularExpressions;

namespace Aw.Hooks.Features.Protocol.Pipeline;

/// <summary>Reads the repo one 'gh pr merge|comment|review' names, and refuses a flag it doesn't know.</summary>
internal sealed partial class GhPrArguments
{
    // These go around the merge rules of the repo, or merge at a time nobody chose: never unattended.
    private static readonly string[] _never = ["admin", "auto", "disable-auto"];

    private readonly string _shortValued;
    private readonly string _shortPlain;
    private readonly string[] _valued;
    private readonly string[] _plain;
    private string _cause = "";
    private string _repo = "";

    private GhPrArguments(string verb)
    {
        (_shortValued, _shortPlain, _valued, _plain) = verb switch
        {
            "merge" => ("bFRAt", "dmrs", ["body", "body-file", "repo", "author-email", "match-head-commit", "subject"],
                ["delete-branch", "merge", "rebase", "squash"]),
            "comment" => ("bFR", "ew", ["body", "body-file", "repo", "attach"], ["create-if-none", "delete-last", "edit-last", "editor", "web", "yes"]),
            _ => ("bFR", "acr", (string[])["body", "body-file", "repo"], (string[])["approve", "comment", "request-changes"]),
        };
    }

    /// <summary>The cause of a refusal, or the repo in lower case.</summary>
    internal static (string Cause, string Repo) Repo(string[] words, bool dynamic)
    {
        var read = new GhPrArguments(words[2]) { _cause = dynamic ? "dynamic" : "" };
        read.ReadAll(words);
        if (read._repo.Length == 0)
        {
            read.Fail("norepo");   // gh would pick one from the folder it runs in, and the hook doesn't know that folder
        }

        return (read._cause, read._repo);
    }

    private void ReadAll(string[] words)
    {
        var flags = true;
        var positional = 0;
        for (var i = 3; i < words.Length && _cause.Length == 0; i++)
        {
            if (flags && words[i] == "--")
            {
                flags = false;
            }
            else if (flags && words[i].Length > 1 && words[i][0] == '-')
            {
                i += words[i][1] == '-' ? Long(words, i) : Short(words, i);
            }
            else
            {
                PullRequest(words[i], ++positional);
            }
        }
    }

    private void Fail(string cause) => _cause = _cause.Length == 0 ? cause : _cause;

    private int Long(string[] words, int i)
    {
        var equals = words[i].IndexOf('=', StringComparison.Ordinal);
        var name = equals < 0 ? words[i][2..] : words[i][2..equals];
        if (_valued.Contains(name, StringComparer.Ordinal))
        {
            return Value(name, equals < 0 ? null : words[i][(equals + 1)..], words, i);
        }

        if (_never.Contains(name, StringComparer.Ordinal))
        {
            Fail("never");
        }
        else if (!_plain.Contains(name, StringComparer.Ordinal))
        {
            Fail("flag");
        }

        return 0;
    }

    private int Short(string[] words, int i)
    {
        var word = words[i];
        for (var j = 1; j < word.Length; j++)
        {
            if (_shortValued.Contains(word[j], StringComparison.Ordinal))
            {
                var rest = word[(j + 1)..];
                return Value(word[j] == 'R' ? "repo" : "", rest.Length == 0 ? null : rest.StartsWith('=') ? rest[1..] : rest, words, i);
            }

            if (!_shortPlain.Contains(word[j], StringComparison.Ordinal))
            {
                Fail("flag");
                return 0;
            }
        }

        return 0;
    }

    private int Value(string name, string? attached, string[] words, int i)
    {
        if (attached is null && i + 1 >= words.Length)
        {
            Fail("flag");
            return 0;
        }

        if (name == "repo")
        {
            Target(Slug(attached ?? words[i + 1]));
        }

        return attached is null ? 1 : 0;
    }

    // The pull request: a number, a branch, or a link that names its own repo.
    private void PullRequest(string word, int position)
    {
        if (position > 1)
        {
            Fail("flag");
        }
        else if (word.Contains("://", StringComparison.Ordinal))
        {
            var link = Link.Match(word);
            Target(link.Success ? Slug(link.Groups["repo"].Value) : "");
        }
    }

    private void Target(string repo)
    {
        if (repo.Length == 0 || (_repo.Length > 0 && _repo != repo))
        {
            Fail("repo");
        }
        else
        {
            _repo = repo;
        }
    }

    // Bounded, so a payload-sized -R never reaches git or the refusal.
    private static string Slug(string text)
    {
        var at = text.IndexOf("://", StringComparison.Ordinal);
        var name = at is 4 or 5 && text.StartsWith("http", StringComparison.Ordinal) ? text[(at + 3)..] : text;
        name = name.StartsWith("github.com/", StringComparison.Ordinal) ? name["github.com/".Length..] : name;
        return name.Length <= 256 && OwnerAndName.IsMatch(name) ? name.ToLowerInvariant() : "";
    }

    [GeneratedRegex("^[A-Za-z0-9._-]+/[A-Za-z0-9._-]+\\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 500)]
    private static partial Regex OwnerAndName { get; }

    [GeneratedRegex("^https?://github\\.com/(?<repo>[A-Za-z0-9._-]+/[A-Za-z0-9._-]+)/pull/[0-9]+",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 500)]
    private static partial Regex Link { get; }
}
