using System.Globalization;
using System.Text;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>What a tmux control-mode client said.</summary>
internal abstract record TmuxControlEvent
{
    /// <summary>The answer to one command. Not <paramref name="Ok"/> for a tmux error or a reply over the line limit. <paramref name="Ours"/> is false for the block tmux opens the attach with.</summary>
    internal sealed record Reply(bool Ok, bool Ours, IReadOnlyList<string> Lines) : TmuxControlEvent;

    /// <summary>A pane wrote something. The bytes are not kept: the screen is read with capture-pane.</summary>
    internal sealed record Output(string Pane) : TmuxControlEvent;

    /// <summary>tmux stopped sending a pane's output because this client fell behind.</summary>
    internal sealed record Paused(string Pane) : TmuxControlEvent;

    /// <summary>The client was detached or the session went away.</summary>
    internal sealed record Exited : TmuxControlEvent;
}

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
        if (_reply is not null)
        {
            return Inside(line);
        }

        var text = Encoding.UTF8.GetString(line);
        var parts = text.Split(' ', 4);
        return parts[0] switch
        {
            "%begin" when parts.Length == 4 => Begin(parts),
            "%output" when parts.Length > 1 => new TmuxControlEvent.Output(parts[1]),
            "%extended-output" when parts.Length > 1 => new TmuxControlEvent.Output(parts[1]),
            "%pause" when parts.Length > 1 => new TmuxControlEvent.Paused(parts[1]),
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

    private TmuxControlEvent.Reply? Inside(ReadOnlySpan<byte> line)
    {
        var text = Encoding.UTF8.GetString(line);
        var ok = text.StartsWith("%end " + _id + " ", StringComparison.Ordinal);
        if (ok || text.StartsWith("%error " + _id + " ", StringComparison.Ordinal))
        {
            var reply = new TmuxControlEvent.Reply(ok && !_cut, _ours, _reply!);
            _reply = null;
            return reply;
        }

        if (_reply!.Count < MaxReplyLines)
        {
            _reply.Add(text);
        }
        else
        {
            _cut = true;   // a cut screen must not pass for a whole one
        }

        return null;
    }
}
