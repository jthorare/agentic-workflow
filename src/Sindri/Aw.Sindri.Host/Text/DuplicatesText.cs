using System.Globalization;
using System.Text;
using Aw.CodeIndex.Core.Similarity;
using Aw.CodeIndex.Features.FindDuplicates;

namespace Aw.Sindri.Host.Text;

/// <summary>The plain text of 'sindri index duplicates': the note, then one line per finding, most severe first.</summary>
internal static class DuplicatesText
{
    /// <summary>Renders an answer.</summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The text, ending in a newline.</returns>
    internal static string Answer(DuplicatesAnswer answer)
    {
        var text = new StringBuilder();
        _ = text.Append(answer.State == DuplicatesState.NotIndexed ? "not indexed: " : "duplicates: ").Append(answer.Note).Append('\n');
        foreach (var f in answer.Findings.OrderBy(f => f.Severity).ThenBy(f => f.Path, StringComparer.Ordinal).ThenBy(f => f.Line))
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{Word(f.Severity),-10} {f.Path}:{f.Line} {f.Symbol} repeats {f.ExistingPath}:{f.ExistingLine} {f.ExistingSymbol} (similarity {f.Similarity:0.00}, {Word(f.Kind)})\n");
        }

        return text.ToString();
    }

    private static string Word(DuplicateSeverity severity) => severity switch
    {
        DuplicateSeverity.Blocking => "blocking",
        DuplicateSeverity.Issue => "issue",
        DuplicateSeverity.Suggestion => "suggestion",
        _ => "suggestion",
    };

    private static string Word(DuplicateKind kind) => kind == DuplicateKind.Test ? "test" : "logic";
}
