using System.Globalization;
using System.Text;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Reads tmux control mode line by line. Inside a reply every line is data, and only the '%end' or '%error' with the time and number of its
/// '%begin' closes it, so a pane that shows such a line can't end the reply.
/// </summary>
internal sealed class TmuxControlParser
{
    private const int MaxReplyLines = 4096;
    private List<string>? _reply;
    private string _id = string.Empty;
    private bool _ours;
    private bool _cut;

    /// <summary>Takes one line without its '\n'; returns what it completes, or null.</summary>
    /// <param name="line">The line as UTF-8 bytes.</param>
    /// <returns>The event, or null when the line completes nothing.</returns>
    public TmuxControlEvent? Feed(ReadOnlySpan<byte> line)
    {
        if (_reply is { } open)
        {
            return Inside(open, line);
        }

        var text = Encoding.UTF8.GetString(line);
        var parts = text.Split(' ', 4);
        return parts[0] switch
        {
            "%begin" when parts.Length == 4 => Begin(parts),
            "%output" when parts.Length > 1 => new TmuxControlEvent.Output(parts[1]),
            "%extended-output" when parts.Length > 1 => new TmuxControlEvent.Output(parts[1]),
            "%pause" when parts.Length > 1 => new TmuxControlEvent.Paused(parts[1]),
            "%session-changed" when parts.Length > 1 => new TmuxControlEvent.Attached(parts[1]),
            "%exit" => new TmuxControlEvent.Exited(),
            _ => null,
        };
    }

    private TmuxControlEvent? Begin(string[] parts)
    {
        _reply = [];
        _cut = false;
        _id = parts[1] + " " + parts[2];
        _ours = int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var flags) && (flags & 1) != 0;
        return null;
    }

    private TmuxControlEvent.Reply? Inside(List<string> open, ReadOnlySpan<byte> line)
    {
        var text = Encoding.UTF8.GetString(line);
        var ok = text.StartsWith("%end " + _id + " ", StringComparison.Ordinal);
        if (ok || text.StartsWith("%error " + _id + " ", StringComparison.Ordinal))
        {
            var reply = new TmuxControlEvent.Reply(ok && !_cut, _ours, open);
            _reply = null;
            return reply;
        }

        if (open.Count < MaxReplyLines)
        {
            open.Add(text);
        }
        else
        {
            _cut = true;   // a cut screen must not pass for a whole one
        }

        return null;
    }
}
