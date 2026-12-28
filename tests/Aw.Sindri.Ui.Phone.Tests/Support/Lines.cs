using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>Reads the lines a sentence is drawn in.</summary>
internal static class Lines
{
    /// <summary>Fails when a line ends inside a word.</summary>
    /// <param name="words">The drawn sentence.</param>
    internal static void NoWordIsCut(TextBlock words)
    {
        var text = words.Text!;
        foreach (var line in words.TextLayout.TextLines)
        {
            var end = Math.Min(line.FirstTextSourceIndex + line.Length, text.Length);   // the last line counts one past the text
            Assert.True(
                end == text.Length || char.IsWhiteSpace(text[end - 1]) || char.IsWhiteSpace(text[end]) || text[end - 1] == '-',
                $"a word is cut: \"{text[line.FirstTextSourceIndex..end]}\" of \"{text}\"");
        }
    }
}
