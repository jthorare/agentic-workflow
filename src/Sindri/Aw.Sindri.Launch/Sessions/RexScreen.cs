using System.Globalization;

namespace Aw.Sindri.Infrastructure.Sessions;

/// <summary>What one capture of a Rex block read: its rows, oldest first, with their ANSI colours.</summary>
/// <param name="Text">The rows, one per line. Rex ends the colours of a row in that row, so a slice of the rows keeps its colours.</param>
/// <param name="From">Where in Rex's output the text starts, in bytes: more than 0 when only the newest part of a long history was read. Two captures count the same rows only when it is the same.</param>
/// <param name="Alternate">True while a full-screen program has the alternate screen, which has no history.</param>
/// <param name="Mouse">True while the program asked for the mouse.</param>
internal sealed record RexScreen(string Text, long From = 0, bool Alternate = false, bool Mouse = false)
{
    /// <summary>Takes the terminal modes Rex wrote before the rows (`ESC [ ? 1049 h`) off <paramref name="content"/>.</summary>
    /// <param name="content">What `format` returned with `extra_modes`.</param>
    /// <returns>The rows and the modes that matter for scrolling.</returns>
    internal static RexScreen Read(string content)
    {
        var (at, alternate, mouse) = (0, false, false);
        while (NextMode(content, at) is { } mode)
        {
            at = mode.End;
            alternate |= mode.Set is 47 or 1047 or 1049;
            mouse |= mode.Set is 9 or 1000 or 1002 or 1003;
        }

        return new RexScreen(content[at..], From: 0, alternate, mouse);
    }

    // Set is the private mode that is switched on, null for any other. A colour ends in 'm', so the first row's own colours are not read as a mode.
    private static (int End, int? Set)? NextMode(string content, int at)
    {
        if (string.CompareOrdinal(content, at, "\u001b[", 0, 2) != 0)
        {
            return null;
        }

        var end = at + 2;
        while (end < content.Length && (char.IsAsciiDigit(content[end]) || content[end] == '?'))
        {
            end++;
        }

        if (end == content.Length || content[end] is not ('h' or 'l'))
        {
            return null;
        }

        var isPrivate = content[end] == 'h' && content[at + 2] == '?';
        return (end + 1, isPrivate && int.TryParse(content.AsSpan((at + 3)..end), NumberStyles.None, CultureInfo.InvariantCulture, out var mode) ? mode : null);
    }
}
