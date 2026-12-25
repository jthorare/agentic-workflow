using Aw.Kernel.Dates;

namespace Aw.Sindri.Ui.ViewModels.Todo;

/// <summary>
/// The quick-add box's due-word rule (todo spec §3.2, D7): <see cref="DueWords.Split"/>, the CLI's own rule, says which trailing word or
/// two-word date is a day and which one.
/// A closing quote mark keeps the day word as text: it is dropped and the word stays, with no date.
/// </summary>
internal static class TodoQuickParse
{
    /// <summary>Reads the text.</summary>
    /// <param name="input">What was typed.</param>
    /// <param name="today">Today in the machine's time zone.</param>
    /// <returns>The text to save and the day it read, if any. A day word with nothing before it stays text.</returns>
    internal static QuickParsed Parse(string input, DateOnly today)
    {
        var text = (input ?? string.Empty).Trim();
        var quoted = text.Length > 1 && text[^1] == '"';
        var body = quoted ? text[..^1].TrimEnd() : text;
        var read = DueWords.Split(body, today);
        if (read.IsError || read.Value.Due is not { } due)
        {
            var oneWord = !body.Any(char.IsWhiteSpace);   // the quote on a lone word is dropped, whatever the word
            return new QuickParsed(quoted && oneWord ? body : text, Due: null);
        }

        return quoted ? new QuickParsed(body, Due: null) : new QuickParsed(read.Value.Text, due);
    }
}
