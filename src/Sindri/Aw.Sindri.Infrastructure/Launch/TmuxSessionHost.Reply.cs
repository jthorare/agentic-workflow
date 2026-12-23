using System.Collections.Concurrent;
using System.ComponentModel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class TmuxSessionHost
{
    // why: Codex reads an Enter that follows typed text at once as part of a paste, so it adds a new line and submits nothing
    private static readonly TimeSpan _submitPause = TimeSpan.FromMilliseconds(500);

    // why: one line at a time per session, or another line lands in the input box before this one's Enter (issue 5823)
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _typing = new(StringComparer.Ordinal);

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
        var typing = Typing(host);
        await typing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!await AcceptsInput(host, cancellationToken).ConfigureAwait(false))
            {
                return CardReplySend.Refused;
            }

            return await TypeThenEnter(host, line, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = typing.Release();
        }
    }

    /// <summary>Types <paramref name="text"/> and Enter into the session's pane, after any line being typed into it.</summary>
    /// <param name="host">The session.</param>
    /// <param name="text">One line, typed literally.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>True when tmux took both keys; false when the session is gone or tmux could not be asked.</returns>
    internal async ValueTask<bool> SendLine(HostRef host, string text, CancellationToken cancellationToken)
    {
        var typing = Typing(host);
        await typing.WaitAsync(cancellationToken).ConfigureAwait(false);
        return await TypeThenRelease(typing, host, text, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>As <see cref="SendLine"/>, but types nothing when a line is being typed into the session.</summary>
    /// <param name="host">The session.</param>
    /// <param name="text">One line, typed literally.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What became of the line.</returns>
    internal async ValueTask<NudgeSent> TrySendLine(HostRef host, string text, CancellationToken cancellationToken)
    {
        var typing = Typing(host);
        if (!await typing.WaitAsync(TimeSpan.Zero, cancellationToken).ConfigureAwait(false))
        {
            return NudgeSent.Busy;
        }

        return await TypeThenRelease(typing, host, text, cancellationToken).ConfigureAwait(false) ? NudgeSent.Typed : NudgeSent.NotTyped;
    }

    private SemaphoreSlim Typing(HostRef host)
    {
        ArgumentNullException.ThrowIfNull(host);
        return _typing.GetOrAdd(host.Name, static _ => new SemaphoreSlim(1, 1));
    }

    private async ValueTask<bool> TypeThenRelease(SemaphoreSlim typing, HostRef host, string text, CancellationToken cancellationToken)
    {
        try
        {
            var sent = await TypeThenEnter(host, text, cancellationToken).ConfigureAwait(false);
            if (sent == CardReplySend.Unknown)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            return sent == CardReplySend.Sent;
        }
        finally
        {
            _ = typing.Release();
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
