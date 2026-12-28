using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of the queue's searches (issue 2980).</summary>
internal static partial class Labels
{
    internal static string ReviewsNoMatch(string query) => "Nothing matches \"" + query + "\" in the pull requests listed here.";

    internal static string ReviewsSearchName(string query, int count) => string.Create(CultureInfo.InvariantCulture, $"Search {query}, {count}");

    internal static string ReviewsSearchRemove(string query) => "Remove the search " + query;
}
