using Aw.Kernel;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Core.Coordination;

/// <summary>
/// Submits a line to a Claude pane and checks it went in: a long line typed with its Enter in one call is pasted and the Enter swallowed, so the
/// text sits in the input box. The line is typed, Enter follows after a pause, and the pane is read back; while the line is still in the
/// input box Enter is pressed again, up to three more times.
/// </summary>
/// <param name="pane">The tmux session.</param>
/// <param name="delay">Waits between the steps.</param>
public sealed class PaneSubmitter(ILanePane pane, IDelay delay)
{
    /// <summary>How long to wait after typing and after Enter.</summary>
    public static readonly TimeSpan Pause = TimeSpan.FromSeconds(1.5);

    /// <summary>How many more times Enter is pressed when the line is still in the input box.</summary>
    public const int Retries = 3;

    private const int ProbeLength = 30;

    private const int LastLineCount = 5;

    private const int SpareClears = 3;

    /// <summary>
    /// The narrowest pane lane-recycle and lane-model type into. At a few columns Claude's frame and prompt row break up and keys get lost (a typed /clear
    /// arrived as /clea/clea/clear, #4598). 40 is a safe floor, not a measured limit.
    /// </summary>
    public const int MinPaneWidth = 40;

    private const string FixColumns = "160";
    private const string FixRows = "40";

    /// <summary>Refuses a pane too narrow to type into. A pane tmux can't measure passes: the submit check still guards it.</summary>
    /// <param name="session">The tmux session name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success, or AW-META-030 naming the session, its width and the resize command.</returns>
    public async ValueTask<Result<Unit>> CheckWidth(string session, CancellationToken cancellationToken)
    {
        var width = await pane.Width(session, cancellationToken).ConfigureAwait(false);
        if (width.IsError || width.Value is not { } columns || columns >= MinPaneWidth)
        {
            return Results.Ok();
        }

        var socket = await pane.Socket(cancellationToken).ConfigureAwait(false);
        var on = socket.IsSuccess && socket.Value is { } name ? $"-L {name} " : string.Empty;
        return MetaErrors.PaneTooNarrow.With(
            $"tmux session {session} is {columns.ToString(System.Globalization.CultureInfo.InvariantCulture)} columns wide and Claude's input box needs at least {MinPaneWidth.ToString(System.Globalization.CultureInfo.InvariantCulture)}; nothing was typed. Widen it, then run the command again: tmux {on}resize-window -t {session} -x {FixColumns} -y {FixRows}");
    }

    /// <summary>How many background agents the lane's Claude waits for, its turn ended and its input box empty (#5491). Its sessions record says "busy" then, as in a turn.</summary>
    /// <param name="session">The tmux session name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The number; null when the screen does not show that wait or can't be read.</returns>
    public async ValueTask<int?> BackgroundWait(string session, CancellationToken cancellationToken)
    {
        var shown = await pane.Capture(session, cancellationToken).ConfigureAwait(false);
        return shown.IsError ? null : BackgroundWaitRow.Agents(shown.Value);
    }

    /// <summary>The same after the caller typed a line: a box that still holds exactly that line counts as empty, because its Enter may be lost.</summary>
    /// <param name="session">The tmux session name.</param>
    /// <param name="typed">The line the caller typed.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The number; null when the screen does not show that wait or can't be read.</returns>
    public async ValueTask<int?> BackgroundWait(string session, string typed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(typed);
        var shown = await pane.Capture(session, cancellationToken).ConfigureAwait(false);
        return shown.IsError ? null : BackgroundWaitRow.Agents(shown.Value, typed);
    }

    /// <summary>Types the line, presses Enter and verifies.</summary>
    /// <param name="session">The tmux session name.</param>
    /// <param name="line">The line.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <param name="exact">Check the input box shows exactly the line before the first Enter (#3443).</param>
    /// <returns>Success, or AW-META-012 when tmux fails or the line never left the input box.</returns>
    public async ValueTask<Result<Unit>> Submit(string session, string line, CancellationToken cancellationToken, bool exact = false)
    {
        var typed = await pane.Type(session, line, cancellationToken).ConfigureAwait(false);
        if (typed.IsError)
        {
            return typed;
        }

        if (exact)
        {
            var checkedBox = await CheckTyped(session, line, cancellationToken).ConfigureAwait(false);
            if (checkedBox.IsError)
            {
                return checkedBox;
            }
        }

        for (var attempt = 0; attempt <= Retries; attempt++)
        {
            await delay.Wait(Pause, cancellationToken).ConfigureAwait(false);
            var entered = await pane.PressEnter(session, cancellationToken).ConfigureAwait(false);
            if (entered.IsError)
            {
                return entered;
            }

            await delay.Wait(Pause, cancellationToken).ConfigureAwait(false);
            var shown = await pane.Capture(session, cancellationToken).ConfigureAwait(false);
            if (shown.IsError)
            {
                return shown.Error;
            }

            // A confirm menu (/model in a session with history) means the line left the box: another Enter would answer it.
            if (!InputHolds(shown.Value, line) || ModelSwitchConfirm.IsShown(shown.Value))
            {
                return Results.Ok();
            }
        }

        return MetaErrors.CommandFailed.With($"the line is still in the input box of {session} after {Retries + 1} Enter presses");
    }

    // The lane's prompt can eat the first keys ("/cl" of "/clear" read as vim keys, #3443): the rest would go in as a prompt. Before any Enter,
    // the input box must hold exactly the line. When it doesn't, or no prompt line can be read even after a second look, no Enter is pressed and
    // the box is cleared, so the next line sent to the pane doesn't append to it and submit both (#3521).
    private async ValueTask<Result<Unit>> CheckTyped(string session, string line, CancellationToken cancellationToken)
    {
        var shown = await Look(session, cancellationToken).ConfigureAwait(false);
        if (shown.IsError)
        {
            return shown.Error;
        }

        var box = InputBox(shown.Value);
        if (box is null)
        {
            shown = await Look(session, cancellationToken).ConfigureAwait(false);
            if (shown.IsError)
            {
                return shown.Error;
            }

            box = InputBox(shown.Value);
        }

        if (box is not null && string.Equals(Squeeze(box), Squeeze(line), StringComparison.Ordinal))
        {
            return Results.Ok();
        }

        var cleared = await Clear(session, shown.Value, cancellationToken).ConfigureAwait(false);
        return box is null
            ? MetaErrors.CommandFailed.With($"no input box (a line starting with ❯) shows in {session} after typing '{line}', so it can't be checked; no Enter was pressed. {cleared} The pane's last lines: {LastLines(shown.Value)}")
            : MetaErrors.CommandFailed.With($"the input box of {session} shows '{box.Trim()}' instead of '{line}' after typing; no Enter was pressed, so nothing was submitted. {cleared}");
    }

    private async ValueTask<Result<string>> Look(string session, CancellationToken cancellationToken)
    {
        await delay.Wait(Pause, cancellationToken).ConfigureAwait(false);
        return await pane.Capture(session, cancellationToken).ConfigureAwait(false);
    }

    // Clears the box and says what became of it. With no box on the screen there is nothing to compare: one clear is sent and reported as unchecked.
    private async ValueTask<string> Clear(string session, string capture, CancellationToken cancellationToken)
    {
        if (InputRows(capture) is { } rows)
        {
            return await ClearRows(session, rows.Count, cancellationToken).ConfigureAwait(false);
        }

        var sent = await pane.ClearInput(session, cancellationToken).ConfigureAwait(false);
        return sent.IsError ? ClearFailed(sent.Error) : "It sent Ctrl+U to clear what was typed; look at the pane before you run it again.";
    }

    // One clear takes one row, so a line an earlier command left above the typed one stays (#5410). The box is read back after every clear and
    // only an empty one counts as cleared. It gets one clear per row it shows and a few more, for rows scrolled out of its view.
    private async ValueTask<string> ClearRows(string session, int rows, CancellationToken cancellationToken)
    {
        string? left = null;
        for (var clear = 0; clear < rows + SpareClears; clear++)
        {
            var sent = await pane.ClearInput(session, cancellationToken).ConfigureAwait(false);
            if (sent.IsError)
            {
                return ClearFailed(sent.Error);
            }

            var after = await Look(session, cancellationToken).ConfigureAwait(false);
            left = after.IsSuccess ? InputBox(after.Value) : null;
            if (left is not null && PromptRow.IsEmpty(left))
            {
                return "It cleared the input box; run it again.";
            }
        }

        return left is null
            ? "It sent Ctrl+U to clear the input box but can't read the box back: look at the pane and clear by hand what is left."
            : $"It could not clear the input box, which still shows '{left.Trim()}': clear it in the pane by hand.";
    }

    private static string ClearFailed(Error error) => $"Clearing the input box failed ({error.Message}): clear it in the pane by hand.";

    /// <summary>The last non-empty lines of a pane capture, joined with " | ", for an error that has to show what the pane held.</summary>
    /// <param name="capture">The captured pane text.</param>
    /// <returns>The lines, or "(empty)".</returns>
    public static string LastLines(string capture)
    {
        ArgumentNullException.ThrowIfNull(capture);
        var lines = capture.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.Length == 0 ? "(empty)" : string.Join(" | ", lines[^Math.Min(LastLineCount, lines.Length)..]);
    }

    /// <summary>Whether the input box (the framed prompt row, down to the next rule) still holds the start of the line. A pane with no prompt reads as submitted.</summary>
    /// <param name="capture">The captured pane text.</param>
    /// <param name="line">The line that was typed.</param>
    /// <returns>True when the text is still being typed.</returns>
    public static bool InputHolds(string capture, string line)
    {
        ArgumentNullException.ThrowIfNull(capture);
        ArgumentNullException.ThrowIfNull(line);
        if (InputBox(capture) is not { } box)
        {
            return false;
        }

        var probe = Squeeze(line);
        return Squeeze(box).Contains(probe[..Math.Min(ProbeLength, probe.Length)], StringComparison.Ordinal);
    }

    // The input box's text without the mark; null when no line starts with it.
    private static string? InputBox(string capture) => InputRows(capture) is { } rows ? string.Concat(rows).TrimStart('❯') : null;

    // The input box's rows: from the last prompt-mark line right under a rule (the box's frame; else the last prompt-mark line) to the next rule. Null when no line starts with it.
    private static List<string>? InputRows(string capture)
    {
        var lines = capture.Split('\n');
        var start = PromptRow.Find(lines);
        if (start < 0)
        {
            return null;
        }

        var box = new List<string>();
        for (var i = start; i < lines.Length && (i == start || !lines[i].StartsWith('─')); i++)
        {
            box.Add(lines[i]);
        }

        return box;
    }

    private static string Squeeze(string text) => new([.. text.Where(static c => !char.IsWhiteSpace(c))]);
}
