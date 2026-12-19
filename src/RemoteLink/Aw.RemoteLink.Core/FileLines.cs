namespace Aw.RemoteLink.Core;

/// <summary>Splits a file's text into lines that keep their own line ends, so putting them back together gives the same bytes.</summary>
internal static class FileLines
{
    /// <summary>Splits the text. An empty text has no line.</summary>
    /// <param name="text">The file text.</param>
    /// <returns>The lines.</returns>
    internal static List<FileLine> Split(string text)
    {
        var lines = new List<FileLine>();
        var start = 0;
        while (start < text.Length)
        {
            var newline = text.IndexOf('\n', start);
            if (newline < 0)
            {
                lines.Add(new FileLine(text[start..], string.Empty));
                break;
            }

            var crlf = newline > start && text[newline - 1] == '\r';
            lines.Add(new FileLine(text[start..(crlf ? newline - 1 : newline)], crlf ? "\r\n" : "\n"));
            start = newline + 1;
        }

        return lines;
    }

    /// <summary>The line end this file uses: its first one, or <c>\n</c> for a file with none.</summary>
    /// <param name="lines">The lines of the file.</param>
    /// <returns>The line end.</returns>
    internal static string LineEnd(List<FileLine> lines) => lines.Select(static l => l.Terminator).FirstOrDefault(static t => t.Length > 0) ?? "\n";
}
