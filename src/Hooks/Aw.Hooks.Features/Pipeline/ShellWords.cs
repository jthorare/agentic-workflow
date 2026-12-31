using System.Text;
using System.Text.RegularExpressions;

namespace Aw.Hooks.Features.Pipeline;

// Lex only. Never expand or execute user-supplied shell syntax.
internal sealed class ShellWords(bool blankQuotes)
{
    private readonly List<string> _words = [];
    private readonly StringBuilder _word = new();
    private char _quote;
    private bool _started;
    private string? _heredoc;

    internal static IEnumerable<(string[] Words, string End)> Commands(string text, bool blankQuotes = false)
    {
        var lexer = new ShellWords(blankQuotes);
        foreach (var line in text.Split('\n'))
        {
            if (lexer._heredoc is { } tag)
            {
                if (line.TrimStart('\t') == tag)
                {
                    lexer._heredoc = null;
                }

                continue;
            }
            foreach (var item in lexer.Line(line + "\n"))
            {
                yield return item;
            }
        }
    }

    private IEnumerable<(string[], string)> Line(string line)
    {
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (Quoted(line, ref i))
            {
                continue;
            }

            if (c == '#' && !_started) { i = line.Length - 1; c = '\n'; }
            if (c is '<' or '>') { Redirect(line, ref i); continue; }
            if (c is ' ' or '\t' or '\r') { Finish(); continue; }
            if (c is not (';' or '|' or '&' or '(' or ')' or '\n')) { Append(c); continue; }
            Finish();
            var end = c.ToString();
            if (c is '&' or '|' && line[i + 1] == c) { end += c; i++; }
            if (_words.Count > 0 || c is '(' or ')')
            {
                yield return (_words.ToArray(), end);
            }

            _words.Clear();
        }
    }

    private void Redirect(string line, ref int i)
    {
        if (_word.Length > 0 && _word.ToString().All(char.IsAsciiDigit)) { _started = false; _word.Clear(); }
        Finish();
        var m = Regex.Match(line[i..], @"^(?<op><<-?|>>?|<)(?:&)?[ \t]*['""\\]?(?<tag>[^ \t;'""&|\n]+)['""]?", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromMilliseconds(100));
        if (!m.Success)
        {
            return;
        }

        if (m.Groups["op"].Value.StartsWith("<<", StringComparison.Ordinal))
        {
            _heredoc = m.Groups["tag"].Value;
        }

        i += m.Length - 1;
    }

    private bool Quoted(string line, ref int i)
    {
        var c = line[i];
        if (c == '\\' && _quote != '\'' && i + 1 < line.Length)
        {
            c = line[++i];
            if (c != '\n' && (!blankQuotes || _quote == 0))
            {
                Append(c);
            }

            return true;
        }
        if (_quote != 0)
        {
            if (_quote == c)
            {
                _quote = default;
            }
            else if (!blankQuotes)
            {
                Append(c);
            }

            return true;
        }
        if (c is not ('\'' or '"'))
        {
            return false;
        }

        _quote = c;
        _started = true;
        return true;
    }

    private void Append(char c) { _started = true; _word.Append(c); }
    private void Finish()
    {
        if (_started)
        {
            _words.Add(_word.ToString());
        }

        _word.Clear();
        _started = false;
    }

    internal static string[] Unwrap(string[] words)
    {
        var wrapper = "";
        for (var i = 0; i < words.Length; i++)
        {
            var w = words[i].Split('/')[^1];
            if (Tokens.OneOf(w, "git", "clove")) { words[i] = w; return words[i..]; }
            if (Tokens.OneOf(w, "!", "{", "then", "do", "if", "else", "while", "until"))
            {
                continue;
            }

            if (Tokens.OneOf(w, "timeout", "sudo", "env", "command", "time", "nohup", "nice", "xargs", "rtk", "exec", "bash", "sh", "zsh"))
            { wrapper = w; continue; }
            if (wrapper.Length > 0 && w.StartsWith('-'))
            {
                if (Tokens.OneOf(w, "-u", "-g", "-U", "-s", "-k", "-n", "-I", "-P"))
                {
                    i++;
                }

                continue;
            }
            if (wrapper == "timeout" && w.Length > 0 && char.IsAsciiDigit(w[0]))
            {
                continue;
            }

            if (words[i].Contains('=', StringComparison.Ordinal))
            {
                continue;
            }

            return words[i..];
        }
        return [];
    }
}
