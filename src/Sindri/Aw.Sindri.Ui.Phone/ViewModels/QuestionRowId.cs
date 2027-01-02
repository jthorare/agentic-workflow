using System.Globalization;
using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Parses a workflow question row ('question:&lt;slug&gt;@&lt;revision&gt;:&lt;occurrence&gt;:&lt;node&gt;[:&lt;item&gt;]') shared by the Needs You tab and headless intents.</summary>
internal static class QuestionRowId
{
    /// <summary>Attempts to parse <paramref name="row"/> as an answerable workflow question.</summary>
    /// <param name="row">The Needs You row.</param>
    /// <param name="target">The parsed run, node, and optional item index.</param>
    /// <returns>True when <paramref name="row"/> is a workflow question with a valid id shape.</returns>
    internal static bool TryParse(NeedsYouRowView row, out QuestionRowTarget target)
    {
        if (!string.Equals(row.AnswerKind, "text", StringComparison.Ordinal)
            || row.Id.Split(':') is not ["question", var at, var occurrence, var node, .. var rest])
        {
            target = default;
            return false;
        }

        int? item = rest is [var text] && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
        target = new QuestionRowTarget($"{at}:{occurrence}", node, item);
        return true;
    }
}
