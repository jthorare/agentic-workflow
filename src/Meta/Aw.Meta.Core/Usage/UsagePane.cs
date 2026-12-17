using Aw.Meta.Core.Lanes;

namespace Aw.Meta.Core.Usage;

/// <summary>Reads a lane's screen for a usage-limit stop.</summary>
internal static class UsagePane
{
    private const int Window = 80;
    private const int BusyWindow = 15;
    private const string Placeholder = "Try \"";

    /// <summary>Reads the end of a pane capture.</summary>
    /// <param name="capture">What tmux capture-pane printed.</param>
    /// <param name="reference">When the screen was looked at.</param>
    /// <param name="local">The zone of a reset time that names none.</param>
    /// <param name="turn">What the lane's sessions record says it is doing.</param>
    /// <returns>What the screen says.</returns>
    internal static PaneUsage Read(string capture, DateTimeOffset reference, TimeZoneInfo local, LaneTurnState turn)
    {
        ArgumentNullException.ThrowIfNull(capture);
        var all = capture.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
        var lines = all.Length > Window ? all[^Window..] : all;
        var at = Array.FindLastIndex(lines, UsageLimitParser.Mentions);
        if (at < 0)
        {
            return new PaneUsage(Stop: null, Current: false, Idle: false);
        }

        var stop = UsageLimitParser.Parse(lines[at], reference, local, seenNow: true);
        if (stop is { ResetsAt: null } && at + 1 < lines.Length && Continues(lines[at + 1]))
        {
            stop = UsageLimitParser.Parse(lines[at].TrimEnd() + " " + lines[at + 1].Trim(), reference, local, seenNow: true) ?? stop;
        }

        var current = !lines.Skip(at + 1).Any(Output);
        var prompt = Coordination.PromptRow.Find(lines);
        var empty = prompt > at && Empty(lines[prompt]);
        return new PaneUsage(stop, current, current && empty && NoTurn(lines, turn));
    }

    /// <summary>Whether the pane sits at an empty input box with nothing running, whatever it printed before.</summary>
    /// <param name="capture">What tmux capture-pane printed.</param>
    /// <param name="turn">What the lane's sessions record says it is doing.</param>
    /// <returns>True at an empty, idle prompt.</returns>
    internal static bool AtEmptyPrompt(string capture, LaneTurnState turn)
    {
        ArgumentNullException.ThrowIfNull(capture);
        var all = capture.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
        var lines = all.Length > Window ? all[^Window..] : all;
        var prompt = Coordination.PromptRow.Find(lines);
        return prompt >= 0 && Empty(lines[prompt]) && NoTurn(lines, turn);
    }

    // The sessions record decides. The screen is asked only when the record says nothing: Claude Code doesn't always print "to interrupt" while a turn runs (#5409).
    private static bool NoTurn(string[] lines, LaneTurnState turn) => turn switch
    {
        LaneTurnState.AtPrompt => true,
        LaneTurnState.Unsaid => !lines.TakeLast(BusyWindow).Any(static l => l.Contains("to interrupt", StringComparison.Ordinal)),
        LaneTurnState.Running or LaneTurnState.Unreadable or _ => false,
    };

    // The wrapped second half of a message line: text, not a rule, a prompt or output.
    private static bool Continues(string line)
    {
        var text = line.Trim();
        return text.Length > 0 && !text.StartsWith('─') && !text.StartsWith('❯') && !Output(line) && !UsageLimitParser.Mentions(line);
    }

    // What the lane printed or was told after the stop: an assistant block or an echoed user prompt.
    private static bool Output(string line)
    {
        var text = line.TrimStart();
        return text.StartsWith('⏺') || text.StartsWith("> ", StringComparison.Ordinal);
    }

    private static bool Empty(string promptLine)
    {
        var typed = promptLine[1..].Trim();
        return typed.Length == 0 || typed.StartsWith(Placeholder, StringComparison.Ordinal);
    }
}
