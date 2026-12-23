using System.ComponentModel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class TmuxSessionHost
{
    // why: Codex reads an Enter that follows typed text at once as part of a paste, so it adds a new line and submits nothing
    private static readonly TimeSpan _submitPause = TimeSpan.FromMilliseconds(500);
    private static readonly Func<ValueTask<bool>> _always = static () => ValueTask.FromResult(true);

    // The session's command is exec'ed (TmuxLaunchScript), so no shell is behind the agent: when it exits, the pane is dead and takes no input.
    internal async ValueTask<bool> AcceptsInput(HostRef host, CancellationToken cancellationToken)
    {
        try
        {
            var asked = await Run(["display-message", "-p", "-t", OptionTarget(host), "#{pane_in_mode} #{pane_dead}"], cancellationToken, _callBudget).ConfigureAwait(false);
            return asked.ExitCode == 0 && string.Equals(asked.Output.Trim(), "0 0", StringComparison.Ordinal);
        }
        catch (Win32Exception)
        {
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    // mayType is asked right before the text and again before Enter: a session's name alone doesn't say which agent runs in it by then
    internal async ValueTask<CardReplySend> SendReply(HostRef host, string line, CancellationToken cancellationToken, Func<ValueTask<bool>>? mayType = null)
    {
        if (!await AcceptsInput(host, cancellationToken).ConfigureAwait(false))
        {
            return CardReplySend.Refused;
        }

        var sent = await TypeThenEnter(host, line, mayType ?? _always, cancellationToken).ConfigureAwait(false);
        return sent == CardReplySend.Sent ? await ReadBack(host, line, cancellationToken).ConfigureAwait(false) : sent;
    }

    // Sent: the input box shows without the text. Unknown: it still holds it. Unchecked: no screen or no box to read (a dialog, another agent's layout).
    private async ValueTask<CardReplySend> ReadBack(HostRef host, string line, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(_submitPause, clock ?? TimeProvider.System, cancellationToken).ConfigureAwait(false);
            var shown = await Run(["capture-pane", "-p", "-t", OptionTarget(host)], cancellationToken, _callBudget).ConfigureAwait(false);
            return (shown.ExitCode == 0 ? AgentInputBox.Holds(shown.Output, line) : null) switch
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

    // a screen that can't be read doesn't stop the typing
    private async ValueTask<bool> AsksToPick(HostRef host, CancellationToken cancellationToken)
    {
        try
        {
            var shown = await Run(["capture-pane", "-p", "-t", OptionTarget(host)], cancellationToken, _callBudget).ConfigureAwait(false);
            return shown.ExitCode == 0 && AgentInputBox.AsksToPick(shown.Output);
        }
        catch (Win32Exception)
        {
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    // Why nothing may be typed now, or null.
    private async ValueTask<CardReplySend?> Hindrance(HostRef host, Func<ValueTask<bool>> mayType, CancellationToken cancellationToken) =>
        await AsksToPick(host, cancellationToken).ConfigureAwait(false) ? CardReplySend.Asking
        : await mayType().ConfigureAwait(false) ? null
        : CardReplySend.Refused;

    // Refused and Asking: nothing was typed. Unknown: the text may be in the input box and was maybe not submitted.
    private async ValueTask<CardReplySend> TypeThenEnter(HostRef host, string line, Func<ValueTask<bool>> mayType, CancellationToken cancellationToken)
    {
        // why: tmux reads a trailing ';' as its own command separator
        var literal = line.EndsWith(';') ? line[..^1] + "\\;" : line;
        var textTyped = false;
        try
        {
            if (await Hindrance(host, mayType, cancellationToken).ConfigureAwait(false) is { } hindrance)
            {
                return hindrance;
            }

            var typed = await Run(["send-keys", "-t", OptionTarget(host), "-l", "--", literal], cancellationToken, _callBudget).ConfigureAwait(false);
            if (typed.ExitCode != 0)
            {
                return CardReplySend.Refused;
            }

            textTyped = true;
            await Task.Delay(_submitPause, clock ?? TimeProvider.System, cancellationToken).ConfigureAwait(false);
            if (!await mayType().ConfigureAwait(false))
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
