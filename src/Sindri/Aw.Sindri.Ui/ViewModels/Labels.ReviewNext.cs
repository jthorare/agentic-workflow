using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The words of "Next pull request" (issue 2980).</summary>
internal static partial class Labels
{
    internal const string ReviewNext = "Next pull request  ]";
    internal const string ReviewBackToList = "Back to the list  ]";

    internal static string ReviewPlace(int at, int of) => string.Create(CultureInfo.InvariantCulture, $"{at} of {of}") + (at == of ? ", the last one" : string.Empty);
}
