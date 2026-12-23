using System.ComponentModel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class TmuxSessionHost
{
    // why: Codex reads an Enter that follows typed text at once as part of a paste, so it adds a new line and submits nothing
    private static readonly TimeSpan _submitPause = TimeSpan.FromMilliseconds(500);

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

    internal async ValueTask<CardReplySend> SendReply(HostRef host, string line, CancellationToken cancellationToken)
    {
        if (!await AcceptsInput(host, cancellationToken).ConfigureAwait(false))
        {
            return CardReplySend.Refused;
        }

        var sent = await TypeThenEnter(host, line, cancellationToken).ConfigureAwait(false);
        return sent == CardReplySend.Sent && !await LeftTheInputBox(host, line, cancellationToken).ConfigureAwait(false) ? CardReplySend.Unknown : sent;
    }

    // True only on a screen that shows the input box without the text. Anything else (no box, a dialog, another agent's layout) is not proof.
    private async ValueTask<bool> LeftTheInputBox(HostRef host, string line, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(_submitPause, clock ?? TimeProvider.System, cancellationToken).ConfigureAwait(false);
            var shown = await Run(["capture-pane", "-p", "-t", OptionTarget(host)], cancellationToken, _callBudget).ConfigureAwait(false);
            return shown.ExitCode == 0 && AgentInputBox.LetGoOf(shown.Output, line);
        }
        catch (Win32Exception)
        {
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    // Refused: nothing was typed. Unknown: the text may be in the input box and was maybe not submitted.
    private async ValueTask<CardReplySend> TypeThenEnter(HostRef host, string line, CancellationToken cancellationToken)
    {
        // why: tmux reads a trailing ';' as its own command separator
        var literal = line.EndsWith(';') ? line[..^1] + "\\;" : line;
        var textTyped = false;
        try
        {
            var typed = await Run(["send-keys", "-t", OptionTarget(host), "-l", "--", literal], cancellationToken, _callBudget).ConfigureAwait(false);
            if (typed.ExitCode != 0)
            {
                return CardReplySend.Refused;
            }

            textTyped = true;
            await Task.Delay(_submitPause, clock ?? TimeProvider.System, cancellationToken).ConfigureAwait(false);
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
