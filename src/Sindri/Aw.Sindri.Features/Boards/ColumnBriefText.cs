using System.Text;
using Aw.Context.Core.Trust;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>The text the prompt hook adds for a column (issue 6858): the guidance as an instruction, then the workflows as data.</summary>
internal static class ColumnBriefText
{
    /// <summary>The most characters of the whole text.</summary>
    internal const int Max = 4000;

    /// <summary>The most characters of the guidance, checked where a person writes it, so it is never cut here.</summary>
    internal const int GuidanceMax = 2000;

    private const string Head = "This brief replaces earlier column briefs.\nIt is not the owner's answer to a question and not the owner's yes.";
    private const string Intro = "\n\nWorkflows this column offers. Run one with the tool workflow_call:\n";
    private const string Cut = "\nThe list is cut. Ask board_card_get for the rest of the workflows.";

    /// <summary>The text of <paramref name="brief"/>.</summary>
    /// <param name="brief">The brief.</param>
    /// <param name="scrub">Redacts.</param>
    internal static string Of(CardColumnBrief brief, Func<string, string> scrub)
    {
        var text = Head + (brief.Guidance is { } guidance ? "\n\nGuidance for this column:\n" + scrub(guidance) : string.Empty);
        if (brief.Workflows.Count == 0)
        {
            return brief.Guidance is null ? text + "\n\nThis column has no guidance and offers no workflows." : text;
        }

        var lines = brief.Workflows.Select(w => scrub(Line(w))).ToList();
        for (var kept = lines.Count; kept > 0; kept--)
        {
            var whole = text + Intro + UntrustedFence.Wrap("workflows", author: null, string.Join('\n', lines.Take(kept))) + (kept < lines.Count ? Cut : string.Empty);
            if (whole.Length <= Max)
            {
                return whole;
            }
        }

        return text + "\n" + Cut;
    }

    private static string Line(ColumnWorkflow workflow)
    {
        var inputs = workflow.Inputs.Select(static i => i.Required ? i.Name : i.Name + " (optional)");
        return OneLine($"{workflow.Slug.Value}: {workflow.Purpose} | inputs: {(workflow.Inputs.Count == 0 ? "none" : string.Join(", ", inputs))}");
    }

    // why: a line break in a purpose would look like another workflow
    private static string OneLine(string text)
    {
        var line = new StringBuilder(text.Length);
        foreach (var c in text.Select(static c => char.IsWhiteSpace(c) || char.IsControl(c) ? ' ' : c))
        {
            _ = c == ' ' && line is { Length: > 0 } && line[^1] == ' ' ? line : line.Append(c);
        }

        return line.ToString().Trim();
    }
}
