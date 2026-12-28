using System.Collections.Concurrent;
using System.ComponentModel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class TmuxSessionHost
{
    // why: Codex reads an Enter that follows typed text at once as part of a paste, so it adds a new line and submits nothing
    private static readonly TimeSpan _submitPause = TimeSpan.FromMilliseconds(500);
    private static readonly Func<ValueTask<bool>> _always = static () => ValueTask.FromResult(true);

    // why: text and Enter are two tmux calls with a pause between, and what another caller types in it is submitted with them as one message (issue 5823)
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _typing = new(StringComparer.Ordinal);

    // The session's command is exec'ed (TmuxLaunchScript), so no shell is behind the agent: when it exits, the pane is dead and takes no input.
    internal async ValueTask<TerminalInput> Input(HostRef host, CancellationToken cancellationToken)
    {
        try
        {
            var asked = await Run(["display-message", "-p", "-t", OptionTarget(host), "#{pane_in_mode} #{pane_dead}"], cancellationToken, _callBudget).ConfigureAwait(false);
            return asked.ExitCode == 0 ? Said(asked.Output.Trim()) : IsGone(asked.Error) ? TerminalInput.Missing : TerminalInput.Unknown;
        }
        catch (Win32Exception)
        {
            return TerminalInput.Unknown;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return TerminalInput.Unknown;
        }
    }

    // "in a mode" and "dead"; tmux answers with empty fields and exit code 0 when the session does not exist
    private static TerminalInput Said(string fields) => fields.Split(' ') switch
    {
        [""] => TerminalInput.Missing,
        [_, "1"] => TerminalInput.Ended,
        ["0", "0"] => TerminalInput.Ready,
        [_, "0"] => TerminalInput.Scrolled,
        _ => TerminalInput.Unknown,
    };

    /// <summary>Whether a line is being typed into the session now.</summary>
    /// <param name="host">The session.</param>
    /// <returns>True from the first key until the last.</returns>
    internal bool Typing(HostRef host) => _typing.TryGetValue(OptionTarget(host), out var pane) && pane.CurrentCount == 0;

    // waits for the line being typed, then keeps every other one out until the result is disposed
    private async ValueTask<IDisposable> Keyboard(HostRef host, CancellationToken cancellationToken)
    {
        var pane = _typing.GetOrAdd(OptionTarget(host), static _ => new SemaphoreSlim(1, 1));
        await pane.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Release(pane);
    }

    private sealed class Release(SemaphoreSlim pane) : IDisposable
    {
        public void Dispose() => pane.Release();
    }

    // mayType is asked right before the text and again before Enter: a session's name alone doesn't say which agent runs in it by then.
    // careful: nothing is typed into a screen that can't be read, and Enter only goes into a box that still holds the text. Without it an unreadable screen stops nothing.
    internal async ValueTask<CardReplySend> SendReply(HostRef host, string line, CancellationToken cancellationToken, Func<ValueTask<bool>>? mayType = null, CarefulTyping? careful = null)
    {
        using var keyboard = await Keyboard(host, cancellationToken).ConfigureAwait(false);
        if (await Input(host, cancellationToken).ConfigureAwait(false) != TerminalInput.Ready)
        {
            return CardReplySend.Refused;
        }

        var sent = await TypeThenEnter(host, line, mayType ?? _always, careful, cancellationToken).ConfigureAwait(false);
        return sent == CardReplySend.Sent ? await ReadBack(host, line, cancellationToken).ConfigureAwait(false) : sent;
    }

    // Sent: the input box shows without the text. Unknown: it still holds it. Unchecked: no screen or no box to read (a dialog, another agent's layout).
    private async ValueTask<CardReplySend> ReadBack(HostRef host, string line, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(_submitPause, _clock, cancellationToken).ConfigureAwait(false);
            var shown = await Screen(host, cancellationToken).ConfigureAwait(false);
            return (shown is null ? null : AgentInputBox.Holds(shown, line)) switch
            {
                true => CardReplySend.Unknown,
                false => CardReplySend.Sent,
                null => CardReplySend.Unchecked,
            };
        }
        catch (Win32Exception)
        {
            return CardReplySend.Unchecked;
        }
        catch (OperationCanceledException)
        {
            return CardReplySend.Unchecked;
        }
    }

    // The screen now, or null when tmux can't show it.
    private async ValueTask<string?> Screen(HostRef host, CancellationToken cancellationToken)
    {
        try
        {
            var shown = await Run(["capture-pane", "-p", "-t", OptionTarget(host)], cancellationToken, _callBudget).ConfigureAwait(false);
            return shown.ExitCode == 0 ? shown.Output : null;
        }
        catch (Win32Exception)
        {
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    // why: a question can appear during the pause, so the screen is read again directly before Enter; only the milliseconds between are left
    private async ValueTask<bool> MayEnter(HostRef host, string line, string? before, CarefulTyping? careful, CancellationToken cancellationToken) =>
        await Screen(host, cancellationToken).ConfigureAwait(false) is { } screen
            ? !AgentInputBox.AsksToPick(screen, before, line) && (careful is null || AgentInputBox.Shows(screen, line) == true)
            : careful is null;

    // Why nothing may be typed now, or null; and the screen that was looked at.
    private async ValueTask<(CardReplySend? Why, string? Screen)> Hindrance(HostRef host, Func<ValueTask<bool>> mayType, CarefulTyping? careful, CancellationToken cancellationToken)
    {
        var screen = await Screen(host, cancellationToken).ConfigureAwait(false);
        // why: with no input box the text would stay where it lands, and never get its Enter
        if (careful is not null && (screen is null || AgentInputBox.Shows(screen, "x") is null) && !(screen is not null && AgentInputBox.AsksToPick(screen)))
        {
            careful.Unreadable = true;
            return (CardReplySend.Refused, screen);
        }

        CardReplySend? why = screen is not null && AgentInputBox.AsksToPick(screen) ? CardReplySend.Asking
            : await mayType().ConfigureAwait(false) ? null
            : CardReplySend.Refused;
        return (why, screen);
    }

    // Refused and Asking: nothing was typed. Unknown: the text may be in the input box and was maybe not submitted.
    private async ValueTask<CardReplySend> TypeThenEnter(HostRef host, string line, Func<ValueTask<bool>> mayType, CarefulTyping? careful, CancellationToken cancellationToken)
    {
        // why: tmux reads a trailing ';' as its own command separator
        var literal = line.EndsWith(';') ? line[..^1] + "\\;" : line;
        var textTyped = false;
        try
        {
            var (why, before) = await Hindrance(host, mayType, careful, cancellationToken).ConfigureAwait(false);
            if (why is { } hindrance)
            {
                return hindrance;
            }

            var typed = await Run(["send-keys", "-t", OptionTarget(host), "-l", "--", literal], cancellationToken, _callBudget).ConfigureAwait(false);
            if (typed.ExitCode != 0)
            {
                return CardReplySend.Refused;
            }

            textTyped = true;
            await Task.Delay(_submitPause, _clock, cancellationToken).ConfigureAwait(false);
            if (!await mayType().ConfigureAwait(false) || !await MayEnter(host, line, before, careful, cancellationToken).ConfigureAwait(false))
            {
                return CardReplySend.Unknown;
            }

            var entered = await Run(["send-keys", "-t", OptionTarget(host), "Enter"], cancellationToken, _callBudget).ConfigureAwait(false);
            return entered.ExitCode == 0 ? CardReplySend.Sent : CardReplySend.Unknown;
        }
        catch (Win32Exception)
        {
            return CardReplySend.Unknown;
        }
        catch (OperationCanceledException) when (textTyped || !cancellationToken.IsCancellationRequested)
        {
            return CardReplySend.Unknown;
        }
    }
}
