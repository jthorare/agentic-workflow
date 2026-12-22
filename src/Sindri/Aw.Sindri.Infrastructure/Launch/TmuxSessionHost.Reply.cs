using System.ComponentModel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class TmuxSessionHost
{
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

        // why: tmux reads a trailing ';' as its own command separator
        var literal = line.EndsWith(';') ? line[..^1] + "\\;" : line;
        try
        {
            var typed = await Run(["send-keys", "-t", OptionTarget(host), "-l", "--", literal], cancellationToken, _callBudget).ConfigureAwait(false);
            if (typed.ExitCode != 0)
            {
                return CardReplySend.Refused;
            }

            var entered = await Run(["send-keys", "-t", OptionTarget(host), "Enter"], cancellationToken, _callBudget).ConfigureAwait(false);
            return entered.ExitCode == 0 ? CardReplySend.Sent : CardReplySend.Unknown;
        }
        catch (Win32Exception)
        {
            return CardReplySend.Unknown;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return CardReplySend.Unknown;
        }
    }
}
