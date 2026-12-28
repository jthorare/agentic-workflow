using System.Globalization;

namespace Aw.Judge.Core.Questions;

public static partial class UntrustedText
{
    // How much of a prompt's end survives when its fenced blocks can't make room: the question and the reply line.
    private const int KeptEnd = 2_000;

    // Each block's opening line and the line that closes it, for the tags Neutralized defuses inside untrusted text.
    private static readonly Dictionary<string, string> _closers =
        new[] { "brief", "diff", "problem", "check-source", "baseline-failure" }.ToDictionary(static tag => $"<{tag}>", static tag => $"</{tag}>", StringComparer.Ordinal);

    // What a piece of a prompt is: the text around the blocks, a block's text, or the block of choose's options.
    private enum PartKind
    {
        Frame,
        Block,
        Options,
    }

    /// <summary>
    /// A finished prompt with fenced blocks, shortened to fit a provider. The text inside its fenced blocks is cut, the longest first, each cut
    /// marked "[truncated N chars]", so the tags, the question and the reply line stay; the block under "Options:" (choose)
    /// is cut only when emptying the others is not enough. When the rest alone is over the cap, the emptied prompt loses its
    /// middle too. A prompt that fits is unchanged.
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

        var parts = Parts(prompt);
        CutBlocks(parts, PartKind.Block, cap);
        CutBlocks(parts, PartKind.Options, cap);
        var fitted = string.Concat(parts.Select(static p => p.Text));
        return fitted.Length <= cap ? fitted : CutMiddle(fitted, cap);
    }

    /// <summary>
    /// A finished prompt with no fenced block, shortened to fit a provider: its start and its end stay, the middle is marked
    /// "[truncated N chars]". A prompt that fits is unchanged.
    /// </summary>
    /// <param name="prompt">The prompt.</param>
    /// <param name="cap">How many characters to keep; the mark comes on top.</param>
    /// <returns>The capped prompt.</returns>
    public static string CappedMiddle(string prompt, int cap)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        return prompt.Length <= cap ? prompt : CutMiddle(prompt, cap);
    }

    // Shortens the blocks of one kind to one length, the longest first, as far as the whole needs.
    private static void CutBlocks(List<(string Text, PartKind Kind)> parts, PartKind kind, int cap)
    {
        var length = parts.Sum(static p => p.Text.Length);
        var bodies = parts.Where(p => p.Kind == kind).Select(static p => p.Text).ToList();
        if (length <= cap || bodies.Count == 0)
        {
            return;
        }

        var frame = length - bodies.Sum(static b => b.Length);
        var limit = FairCut.Limit(bodies.Max(static b => b.Length), keep => frame + bodies.Sum(b => Shortened(b, keep).Length) <= cap);
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i].Kind == kind)
            {
                parts[i] = (Shortened(parts[i].Text, limit), kind);
            }
        }
    }

    // The prompt in order, split into the text inside its blocks and everything around it.
    private static List<(string Text, PartKind Kind)> Parts(string prompt)
    {
        List<(string Text, PartKind Kind)> parts = [];
        int done = 0, at = 0, body = 0;
        string? closer = null;
        var before = "";
        var kind = PartKind.Block;
        foreach (var line in prompt.Split('\n'))
        {
            if (closer is null)
            {
                closer = _closers.GetValueOrDefault(line);
                body = at + line.Length + 1;
                kind = string.Equals(before, "Options:", StringComparison.Ordinal) ? PartKind.Options : PartKind.Block;
            }
            else if (string.Equals(line, closer, StringComparison.Ordinal))
            {
                if (at - 1 > body)
                {
                    parts.Add((prompt[done..body], PartKind.Frame));
                    parts.Add((prompt[body..(at - 1)], kind));
                    done = at - 1;
                }

                closer = null;
            }

            before = line;
            at += line.Length + 1;
        }

        parts.Add((prompt[done..], PartKind.Frame));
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
