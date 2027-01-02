using System.Globalization;
using System.Text;
using Aw.Evidence.Core.Desktop;
using Aw.Evidence.Core.Lint;
using Aw.Evidence.Core.Publishing;
using Aw.Evidence.Core.Visual;

namespace Aw.Evidence.Core.Ios;

/// <summary>An ios-run in Markdown: the outcome, then one row per screen and look with its closed and its open frame, then what failed.</summary>
public static class IosComment
{
    private const int MostFindings = 3;

    /// <summary>Renders the run.</summary>
    /// <param name="summary">The run.</param>
    /// <param name="picture">What stands in the table for a frame: its path, or an embedded image.</param>
    /// <returns>The Markdown.</returns>
    public static string Render(IosSummary summary, Func<string, string> picture)
    {
        var outcome = summary.Outcome == DesktopOutcome.Passed ? "passed" : "⚠ " + summary.Outcome.ToString().ToLowerInvariant();
        var device = summary.Device is { Length: > 0 } name ? Cell(name) : "no simulator";
        var app = summary.AppBuild is { } build ? $", app {build}" : string.Empty;
        var text = new StringBuilder()
            .Append("## iPhone Duo evidence: ").AppendLine(outcome).AppendLine()
            .Append(Cell(summary.Headline)).Append(" (").Append(device).Append(app).AppendLine(")").AppendLine();
        if (summary.Frames.Count == 0)
        {
            return text.ToString();
        }

        _ = text.AppendLine("| Screen | Closed | Open |").AppendLine("|---|---|---|");
        foreach (var screen in summary.Frames.GroupBy(static f => (f.Name, f.Look)))
        {
            _ = text.Append("| ").Append(screen.Key.Name);
            if (screen.Key.Look != IosLook.Light)
            {
                _ = text.Append(", ").Append(IosLooks.NameOf(screen.Key.Look));
            }

            foreach (var pose in IosPoses.All)
            {
                _ = text.Append(" | ").Append(screen.FirstOrDefault(f => f.Pose == pose) is { } frame ? FrameCell(frame, picture) : "not captured");
            }

            _ = text.AppendLine(" |");
        }

        return text.ToString();
    }

    /// <summary>Why a frame failed, on one line.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The problem, the first findings, or the verdict with its reasons.</returns>
    public static string WhyNot(IosFrameResult frame)
    {
        if (frame.Problem is { } problem)
        {
            return problem;
        }

        List<string> why = [.. frame.Lint.Take(MostFindings).Select(static f => $"{RuleName(f.Rule)}: {f.Selector} {f.Detail}")];
        if (frame.Lint.Count > MostFindings)
        {
            why.Add(string.Create(CultureInfo.InvariantCulture, $"{frame.Lint.Count - MostFindings} more"));
        }

        if (frame.Verdict is not (Verdict.Unchanged or Verdict.LooksRight))
        {
            why.Add(string.Join("; ", ["visual: " + EvidenceComment.VerdictName(frame.Verdict), .. frame.Reasons]));
        }

        return string.Join("; ", why);
    }

    private static string FrameCell(IosFrameResult frame, Func<string, string> picture)
    {
        var image = frame.Problem is null ? picture(frame.Files.Frame) + "<br>" : string.Empty;
        return image + (frame.Passed ? "pass, " + EvidenceComment.VerdictName(frame.Verdict) : "**FAIL**: " + Cell(WhyNot(frame)));
    }

    // Words of the app and of the judge stay inside their cell and mention nobody.
    private static string Cell(string text) =>
        text.ReplaceLineEndings(" ")
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace("|", "\\|", StringComparison.Ordinal)
            .Replace("@", "@\u200B", StringComparison.Ordinal);

    private static string RuleName(LintRule rule) => rule switch
    {
        LintRule.Overlap => "overlap",
        LintRule.MisalignedEdge => "edges out of line",
        LintRule.TruncatedLabel => "cut label",
        LintRule.Clipped => "clipped",
        LintRule.MissingHoverFocus => "no hover or focus style",
        LintRule.NonTokenColor => "color outside the tokens",
        LintRule.PhoneOverflow => "past the edge",
        LintRule.UnresolvedPlaceholder => "placeholder",
        LintRule.TouchTarget => "touch target",
        LintRule.LowContrast => "contrast",
        LintRule.SlicedText => "cut letters",
        LintRule.FirstCard => "first card",
        LintRule.ScreenSize => "screen size",
        LintRule.CutByScreen => "cut by the screen",
        LintRule.StatusColumn => "under the clock",
        LintRule.Keyboard => "keyboard",
        LintRule.LostOnFold => "lost on the fold",
        _ => rule.ToString(),
    };
}
