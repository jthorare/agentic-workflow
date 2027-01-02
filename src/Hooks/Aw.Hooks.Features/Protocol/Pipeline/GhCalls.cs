using System.Text;
using System.Text.RegularExpressions;

namespace Aw.Hooks.Features.Protocol.Pipeline;

/// <summary>
/// Reads the gated gh commands (gh pr merge, comment, review) of one shell text for external-write-guard. It only ever opens a call, so everything it can't
/// read is a refusal: a gh command is its command's first word, names its repo, holds no variable, substitution or glob, and has known flags only.
/// </summary>
internal sealed partial class GhCalls
{
    private const string Plain = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._-";

    private static readonly string[] _control = ["for", "select", "while", "until", "do", "if", "then", "elif", "else", "case"];

    private readonly List<string> _words = [];
    private readonly StringBuilder _word = new();
    private char _quote;
    private bool _inWord;
    private bool _redirect;
    private bool _dynamic;
    private bool _stopped;

    /// <summary>Each call as its verb and its repo in lower case.</summary>
    internal List<(string Verb, string Repo)> Found { get; } = [];

    /// <summary>The first thing that makes the text unreadable or never allowed; empty when there is none.</summary>
    internal string Refusal { get; private set; } = "";

    internal static GhCalls Read(string text)
    {
        var calls = new GhCalls();
        foreach (var line in text.Split('\n'))
        {
            calls.Line(line);
            if (calls._stopped)
            {
                return calls;
            }
        }

        if (calls._quote != 0)
        {
            calls.Refuse("quote");
        }

        calls.EndCommand();
        return calls;
    }

    private void Refuse(string cause) => Refusal = Refusal.Length == 0 ? cause : Refusal;

    // Where the word ends is more than this reads.
    private void Stop(string cause)
    {
        Refuse(cause);
        _stopped = true;
    }

    private void Line(string line)
    {
        for (var i = 0; i < line.Length && !_stopped; i++)
        {
            var next = i + 1 < line.Length ? line[i + 1] : '\0';
            if (line[i] == '\\' && _quote != '\'' && next == '\0')
            {
                return;   // the next line goes on with this word
            }

            i += Step(line, i, next);
        }

        if (_stopped)
        {
            return;
        }

        if (_quote == 0)
        {
            EndCommand();
        }
        else
        {
            Append('\n');
        }
    }

    // Reads the character at i, and returns how many more it took.
    private int Step(string line, int i, char next)
    {
        var c = line[i];
        if (Plain.Contains(c, StringComparison.Ordinal) || (_quote == '\'' && c != '\''))
        {
            Append(c);
            return 0;
        }

        if (_quote != 0)
        {
            return InQuotes(c, next);
        }

        switch (c)
        {
            case '\\':
                Append(next);
                return 1;
            case '\'' or '"':
                _quote = c;
                _inWord = true;
                return 0;
            case '<' or '>':
                return Redirect(c, next);
            case '#' when !_inWord:
                return Comment(line, i);
            default:
                Separator(c, next);
                return 0;
        }
    }

    // Only a line that is all comment is skipped: after a command a # may be text, and the rest of the line could hide a second command.
    private int Comment(string line, int i)
    {
        if (_words.Count > 0 || _redirect || !string.IsNullOrWhiteSpace(line[..i]))
        {
            Stop("comment");
        }

        return line.Length;
    }

    private int InQuotes(char c, char next)
    {
        if (c == _quote)
        {
            _quote = default;
            return 0;
        }

        if (c == '\\' && next is '$' or '`' or '"' or '\\')
        {
            Append(next);
            return 1;
        }

        if (c == '`' || (c == '$' && next is '(' or '{' or '['))
        {
            Stop("dynamic");
            return 0;
        }

        _dynamic |= c == '$';
        Append(c);
        return 0;
    }

    private void Separator(char c, char next)
    {
        if (Unreadable(c, next))
        {
            Stop("dynamic");
        }
        else if (c is ' ' or '\t' || (c == '&' && next == '>'))
        {
            EndWord();
        }
        else if (c is ';' or '&' or '|' or '(' or ')')
        {
            EndCommand();
        }
        else
        {
            _dynamic |= c is '$' or '*' or '?' or '{' or '[';
            Append(c);
        }
    }

    // A $-quoted word, a backtick, ${ and $[, arithmetic, and a ( that belongs to a word.
    private bool Unreadable(char c, char next) => c switch
    {
        '`' => true,
        '$' => next is '\'' or '{' or '[',
        '(' => next == '(' || (_inWord && !(_word.Length > 0 && _word[^1] == '$')),
        _ => false,
    };

    private int Redirect(char c, char next)
    {
        if ((c == '<' && next == '<') || next == '(')
        {
            Stop("heredoc");
            return 0;
        }

        if (_word.Length > 0 && _word.ToString().All(char.IsAsciiDigit))
        {
            _word.Clear();
            _inWord = false;
        }

        EndWord();
        _redirect = true;
        return next is '>' or '&' or '|' ? 1 : 0;
    }

    private void Append(char c)
    {
        _word.Append(c);
        _inWord = true;
    }

    // A redirect goes with its target. That must be a plain file name or number: bash expands the word after >& twice, and in '>&-gh' it ends the target at the dash.
    private void EndWord()
    {
        if (!_inWord)
        {
            return;
        }

        if (!_redirect)
        {
            _words.Add(_word.ToString());
        }
        else if (!PlainTarget.IsMatch(_word.ToString()))
        {
            Refuse("redirect");
        }

        _redirect = false;
        _inWord = false;
        _word.Clear();
    }

    private void EndCommand()
    {
        EndWord();
        if (_redirect)
        {
            Refuse("redirect");
            _redirect = false;
        }

        if (_words.Count > 0)
        {
            Command([.. _words]);
        }

        _dynamic = false;
        _words.Clear();
    }

    private void Command(string[] words)
    {
        if (words is ["gh", "pr", "merge" or "comment" or "review", ..])
        {
            var (cause, repo) = GhPrArguments.Repo(words, _dynamic);
            if (cause.Length > 0)
            {
                Refuse(cause);
            }
            else
            {
                Found.Add((words[2], repo));
            }
        }
        else if (_control.Contains(words[0], StringComparer.Ordinal) || FlagBeforeVerb(words) || HidesCall(string.Join(' ', words)))
        {
            Refuse("wrapped");
        }
        else if (words is ["gh", ..] && words.Skip(1).Take(words is [_, "pr", ..] ? 2 : 1).Any(static w => w.Contains('$', StringComparison.Ordinal)))
        {
            Refuse("dynamic");
        }
    }

    private static bool FlagBeforeVerb(string[] words) => words is ["gh", ['-', ..], ..] or ["gh", "pr", ['-', ..], ..];

    private static bool HidesCall(string text)
    {
        try
        {
            return Gated.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return true;
        }
    }

    [GeneratedRegex("^(-|[A-Za-z0-9_.,/~+:@%=][A-Za-z0-9_.,/~+:@%=-]*)\\z",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 500)]
    private static partial Regex PlainTarget { get; }

    // The gated commands in a text, with any flags (and their values) between the words.
    [GeneratedRegex("gh[ \\t\\n]+(-[^ \\t\\n]*[ \\t\\n]+([^- \\t\\n][^ \\t\\n]*[ \\t\\n]+)?)*pr[ \\t\\n]+"
        + "(-[^ \\t\\n]*[ \\t\\n]+([^- \\t\\n][^ \\t\\n]*[ \\t\\n]+)?)*(merge|comment|review)",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 500)]
    private static partial Regex Gated { get; }
}
