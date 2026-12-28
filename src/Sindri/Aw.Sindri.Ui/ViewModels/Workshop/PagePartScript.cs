using System.Globalization;
using System.Text.Json;

namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>The script that names the part of a page under a point (page-part.js).</summary>
internal static class PagePartScript
{
    private static string Body { get; } = Load();

    /// <summary>The call for one point.</summary>
    /// <param name="across">How far across the window, 0 to 1.</param>
    /// <param name="down">How far down the window, 0 to 1.</param>
    /// <returns>One expression to run in the page.</returns>
    internal static string At(double across, double down) => string.Create(CultureInfo.InvariantCulture, $"({Body})({across:F6}, {down:F6})");

    /// <summary>The call for one of the parts in view, in the page's order.</summary>
    /// <param name="number">Its number from 0. It counts round, so -1 is the last.</param>
    /// <returns>One expression to run in the page.</returns>
    internal static string Number(int number) => string.Create(CultureInfo.InvariantCulture, $"({Body})(0, 0, {number})");

    /// <summary>The call for a marked part, which can stand somewhere else by now. The point decides when the page has no such part, or two.</summary>
    /// <param name="across">How far across the window it was marked, 0 to 1.</param>
    /// <param name="down">How far down the window it was marked, 0 to 1.</param>
    /// <param name="part">The marked part. Its id and test id are the page's words, so they go in as encoded texts.</param>
    /// <returns>One expression to run in the page.</returns>
    internal static string Again(double across, double down, MarkedPart part) => string.Create(
        CultureInfo.InvariantCulture,
        $"({Body})({across:F6}, {down:F6}, {{\"id\":\"{JsonEncodedText.Encode(part.Id)}\",\"testId\":\"{JsonEncodedText.Encode(part.TestId)}\"}})");

    // why: the notes on top would put a line comment in front of the bracket, so the expression starts at the function
    private static string Load()
    {
        using var stream = typeof(PagePartScript).Assembly.GetManifestResourceStream("page-part.js") ?? throw new InvalidOperationException("page-part.js is not in the assembly");
        using var reader = new StreamReader(stream);
        var text = reader.ReadToEnd();
        return text[text.IndexOf("(function", StringComparison.Ordinal)..].TrimEnd();
    }
}
