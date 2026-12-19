namespace Aw.CodeIndex.Infrastructure.Parsing;

/// <summary>A scanned file: its text, its tokens and, for every bracket, the index of its partner. Everything here is iterative, so a deep file cannot overflow the stack.</summary>
internal sealed class TsCode
{
    private readonly TsToken[] _tokens;
    private readonly int[] _partner;
    private readonly int[] _angleEnd;

    /// <summary>Pairs the brackets of the tokens.</summary>
    /// <param name="text">The file's text.</param>
    /// <param name="tokens">Its tokens.</param>
    /// <param name="maxDepth">The deepest bracket nesting; a deeper file ends 'too-deep'.</param>
    public TsCode(string text, IEnumerable<TsToken> tokens, int maxDepth)
    {
        Text = text;
        _tokens = [.. tokens];
        _partner = Pair(_tokens, maxDepth);
        _angleEnd = PairAngles(_tokens);
    }

    /// <summary>The work done pairing angle brackets and answering lookups; it grows with the token count and never with the square of it.</summary>
    public long AngleSteps { get; private set; }

    /// <summary>The index after the '&gt;' that closes the '&lt;' at <paramref name="open"/>, or <paramref name="open"/> + 1 when that '&lt;' is no generic list (a ';' or the end of its bracket group comes first).</summary>
    /// <param name="open">The index of a '&lt;'.</param>
    /// <returns>The index after its '&gt;', or <paramref name="open"/> + 1.</returns>
    public int AngleEnd(int open)
    {
        AngleSteps++;
        return _angleEnd[open] > 0 ? _angleEnd[open] : open + 1;
    }

    /// <summary>The file's text.</summary>
    public string Text { get; }

    /// <summary>The number of tokens.</summary>
    public int Count => _tokens.Length;

    /// <summary>The token at <paramref name="i"/>.</summary>
    /// <param name="i">An index in range.</param>
    public TsToken this[int i] => _tokens[i];

    /// <summary>The closing bracket of the open one at <paramref name="open"/>, or <see cref="Count"/> when it is never closed.</summary>
    /// <param name="open">The index of an opening bracket.</param>
    /// <returns>The index of its partner.</returns>
    public int Close(int open) => _partner[open] >= 0 ? _partner[open] : _tokens.Length;

    /// <summary>Whether the token is the word.</summary>
    /// <param name="i">An index, in range or not.</param>
    /// <param name="word">The word.</param>
    /// <returns>True when it is.</returns>
    public bool Word(int i, string word) => i >= 0 && i < _tokens.Length && _tokens[i].Kind == TsTokenKind.Word && _tokens[i].Text == word;

    /// <summary>Whether the token is the operator or bracket.</summary>
    /// <param name="i">An index, in range or not.</param>
    /// <param name="punct">The operator.</param>
    /// <returns>True when it is.</returns>
    public bool Punct(int i, string punct) => i >= 0 && i < _tokens.Length && _tokens[i].Kind == TsTokenKind.Punct && _tokens[i].Text == punct;

    /// <summary>Whether the token is a word (identifier or keyword).</summary>
    /// <param name="i">An index, in range or not.</param>
    /// <returns>True when it is.</returns>
    public bool IsWord(int i) => i >= 0 && i < _tokens.Length && _tokens[i].Kind == TsTokenKind.Word;

    /// <summary>Whether the token opens a bracket.</summary>
    /// <param name="i">An index, in range or not.</param>
    /// <returns>True for '(', '[' or '{'.</returns>
    public bool IsOpen(int i) => i >= 0 && i < _tokens.Length && _tokens[i].Kind == TsTokenKind.Punct && TsPunctuation.Opens(_tokens[i].Text);

    /// <summary>The text of the token, or the empty string out of range.</summary>
    /// <param name="i">An index.</param>
    /// <returns>The text.</returns>
    public string TextOf(int i) => i >= 0 && i < _tokens.Length ? _tokens[i].Text : string.Empty;

    private static int[] Pair(TsToken[] tokens, int maxDepth)
    {
        var partner = new int[tokens.Length];
        Array.Fill(partner, -1);
        var open = new Stack<int>();
        for (var i = 0; i < tokens.Length; i++)
        {
            if (tokens[i].Kind != TsTokenKind.Punct)
            {
                continue;
            }

            if (TsPunctuation.Opens(tokens[i].Text))
            {
                open.Push(i);
                ParseLimitGuard.Depth(open.Count, maxDepth);
            }
            else if (TsPunctuation.Closes(tokens[i].Text) && open.Count > 0 && TsPunctuation.Pairs(tokens[open.Peek()].Text, tokens[i].Text))
            {
                var opener = open.Pop();
                partner[opener] = i;
                partner[i] = opener;
            }
        }

        return partner;
    }

    // One pass: a '<' pairs with the next '>' at its own bracket level, and a ';' or the end of the group drops the '<' still open.
    // The stack holds '<' indexes and -1 for each open bracket group.
    private static int[] PairAngles(TsToken[] tokens)
    {
        var end = new int[tokens.Length];
        var open = new Stack<int>();
        for (var i = 0; i < tokens.Length; i++)
        {
            if (tokens[i].Kind == TsTokenKind.Punct)
            {
                Angle(open, end, i, tokens[i].Text);
            }
        }

        return end;
    }

    private static void Angle(Stack<int> open, int[] end, int i, string text)
    {
        if (TsPunctuation.Opens(text))
        {
            open.Push(-1);
        }
        else if (TsPunctuation.Closes(text))
        {
            while (open.Count > 0 && open.Pop() != -1)
            {
            }
        }
        else if (string.Equals(text, ";", StringComparison.Ordinal))
        {
            while (open.Count > 0 && open.Peek() != -1)
            {
                _ = open.Pop();
            }
        }
        else
        {
            Mark(open, end, i, text);
        }
    }

    private static void Mark(Stack<int> open, int[] end, int i, string text)
    {
        if (string.Equals(text, "<", StringComparison.Ordinal))
        {
            open.Push(i);
        }
        else if (string.Equals(text, ">", StringComparison.Ordinal) && open.Count > 0 && open.Peek() != -1)
        {
            end[open.Pop()] = i + 1;
        }
    }
}
