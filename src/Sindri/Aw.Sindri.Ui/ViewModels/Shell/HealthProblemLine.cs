using System.Text.RegularExpressions;
using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>One line under "Needs a look": the problem as served and the glyph that goes with the health word.</summary>
/// <param name="Code">The SND code.</param>
/// <param name="Text">The problem in words.</param>
/// <param name="Glyph">The warning triangle while the health is degraded, the cross for stalled, not running and the rest.</param>
internal sealed record HealthProblemLine(string Code, string Text, StateGlyph Glyph)
{
    /// <summary>The line for a served problem under the given health word.</summary>
    /// <param name="problem">The served problem.</param>
    /// <param name="word">The health word ("degraded", "stalled", ...).</param>
    /// <returns>The line.</returns>
    internal static HealthProblemLine From(HealthProblemView problem, string? word) =>
        new(problem.Code, problem.Text, string.Equals(word, "degraded", StringComparison.Ordinal) ? StateGlyph.Warning : StateGlyph.Down);

    private static readonly Regex _code = new(@"\s*\((?<code>SND-[A-Z]+-\d+)\)", RegexOptions.Compiled | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));

    /// <summary>The line for a card that needs a look (#4010): its words with the code taken out of them and shown on the right.</summary>
    /// <param name="words">The card's words for the problem, such as "linear: retrying in 29 min (SND-CONTEXT-071)".</param>
    /// <param name="code">The card's code when it holds one apart from the words; otherwise the code in the words, or none.</param>
    /// <returns>The amber line.</returns>
    internal static HealthProblemLine Card(string words, string? code)
    {
        var inWords = _code.Match(words);
        var shown = inWords.Success ? _code.Replace(words, string.Empty, 1) : words;
        return new HealthProblemLine(string.IsNullOrEmpty(code) ? inWords.Groups["code"].Value : code, shown, StateGlyph.Warning);
    }
}
