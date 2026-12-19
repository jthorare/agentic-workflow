namespace Aw.CodeIndex.Infrastructure.Parsing;

// Strings, template literals and regular expressions.
internal sealed partial class TsScanner
{
    private const int MaxTemplateNesting = 100;

    private void ReadQuoted(char quote)
    {
        _i++;
        while (_i < text.Length)
        {
            var c = text[_i];
            if (c == '\n')
            {
                return;
            }

            _i += c == '\\' ? 2 : 1;
            if (c == quote)
            {
                return;
            }
        }

        _i = Math.Min(_i, text.Length);
    }

    // _i is on the opening backtick; it ends after the closing one. '${' opens an expression that may hold strings and templates of its own.
    private void SkipTemplate(int depth)
    {
        if (depth > MaxTemplateNesting)
        {
            throw new ParseLimitExceededException(SkipReasons.TooDeep);
        }

        _i++;
        while (_i < text.Length)
        {
            var c = text[_i];
            if (c == '`')
            {
                _i++;
                return;
            }

            if (c == '$' && Peek(1) == '{')
            {
                _i += 2;
                SkipExpression(depth + 1);
            }
            else
            {
                _i += c == '\\' ? 2 : 1;
            }
        }

        _i = Math.Min(_i, text.Length);
    }

    private void SkipExpression(int depth)
    {
        var braces = 1;
        while (_i < text.Length && braces > 0)
        {
            var c = text[_i];
            if (c == '`')
            {
                SkipTemplate(depth);
            }
            else if (c is '"' or '\'')
            {
                ReadQuoted(c);
            }
            else
            {
                braces += c == '{' ? 1 : c == '}' ? -1 : 0;
                _i++;
            }
        }
    }

    // A regex ends at an unescaped '/' outside a class, on its own line; otherwise the '/' is an operator.
    private bool TryReadRegex()
    {
        var j = _i + 1;
        var inClass = false;
        while (j < text.Length && text[j] != '\n')
        {
            var c = text[j];
            if (c == '\\')
            {
                j++;
            }
            else if (c == '[')
            {
                inClass = true;
            }
            else if (c == ']')
            {
                inClass = false;
            }
            else if (c == '/' && !inClass)
            {
                _i = j + 1;
                ReadWhile(char.IsAsciiLetter);
                return true;
            }

            j++;
        }

        return false;
    }
}
