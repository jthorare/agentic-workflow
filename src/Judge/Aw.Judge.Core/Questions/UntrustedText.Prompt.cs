using System.Globalization;

namespace Aw.Judge.Core.Questions;

public static partial class UntrustedText
{
    // How much of a prompt's end survives when its fenced blocks can't make room: the question and the reply line.
    private const int KeptEnd = 2_000;

    // Each block's opening line and the line that closes it, for the tags Neutralized defuses inside untrusted text.
    private static readonly Dictionary<string, string> _closers =
        new[] { "brief", "diff", "problem", "check-source", "baseline-failure" }.ToDictionary(static tag => $"<{tag}>", static tag => $"</{tag}>", StringComparer.Ordinal);

    /// <summary>
    /// A finished prompt shortened to fit a provider. Only the text inside its fenced blocks is cut, the longest first, each
    /// cut marked "[truncated N chars]", so the tags, the question and the reply line stay. A prompt whose blocks can't make
    /// room (a question with no fence) loses its middle instead: the start and the end stay. A prompt that fits is unchanged.
    /// </summary>
    /// <param name="prompt">The prompt, its lines joined by '\n'.</param>
    /// <param name="cap">How many characters to keep; the mark of a cut in the middle comes on top.</param>
    /// <returns>The capped prompt.</returns>
    public static string CappedPrompt(string prompt, int cap)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        if (prompt.Length <= cap)
        {
            return prompt;
        }

        var fitted = CutBlocks(prompt, cap);
        return fitted.Length <= cap ? fitted : CutMiddle(fitted, cap);
    }

    private static string CutBlocks(string prompt, int cap)
    {
        var parts = Parts(prompt);
        var bodies = parts.Where(static p => p.Fenced).Select(static p => p.Text).ToList();
        var frame = prompt.Length - bodies.Sum(static b => b.Length);
        var limit = FairCut.Limit(bodies.Select(static b => b.Length).DefaultIfEmpty().Max(), length => frame + bodies.Sum(b => Shortened(b, length).Length) <= cap);
        return string.Concat(parts.Select(p => p.Fenced ? Shortened(p.Text, limit) : p.Text));
    }

    // The prompt in order, split into the text inside its blocks and everything around it.
    private static List<(string Text, bool Fenced)> Parts(string prompt)
    {
        List<(string Text, bool Fenced)> parts = [];
        int done = 0, at = 0, body = 0;
        string? closer = null;
        foreach (var line in prompt.Split('\n'))
        {
            if (closer is null)
            {
                closer = _closers.GetValueOrDefault(line);
                body = at + line.Length + 1;
            }
            else if (string.Equals(line, closer, StringComparison.Ordinal))
            {
                if (at - 1 > body)
                {
                    parts.Add((prompt[done..body], false));
                    parts.Add((prompt[body..(at - 1)], true));
                    done = at - 1;
                }

                closer = null;
            }

            at += line.Length + 1;
        }

        parts.Add((prompt[done..], false));
        return parts;
    }

    private static string Shortened(string text, int keep)
    {
        if (text.Length <= keep)
        {
            return text;
        }

        var end = keep > 0 && char.IsHighSurrogate(text[keep - 1]) ? keep - 1 : keep;
        return string.Create(CultureInfo.InvariantCulture, $"{text[..end]}\n[truncated {text.Length - end} chars]");
    }

    private static string CutMiddle(string text, int cap)
    {
        var tail = Math.Min(KeptEnd, cap / 2);
        var start = text.Length - tail;
        if (start < text.Length && char.IsLowSurrogate(text[start]))
        {
            start++;
        }

        var head = Shortened(text[..start], cap - tail);
        return $"{head}\n{text[start..]}";
    }
}
