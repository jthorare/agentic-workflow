using System.ComponentModel;
using System.Globalization;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Launch;

internal sealed partial class TmuxSessionHost
{
    private const string StartMarkOption = "@sindri_start";

    /// <inheritdoc/>
    public string Socket => options.Socket;

    /// <inheritdoc/>
    public async ValueTask<TmuxPaneId?> PaneId(HostRef host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        try
        {
            var listed = await Run(["list-panes", "-t", Target(host), "-F", "#{pane_id}"], cancellationToken, _callBudget).ConfigureAwait(false);
            return listed.ExitCode == 0 && listed.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is [{ } pane, ..] && TmuxPaneId.TryFrom(pane, out var id) ? id : null;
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

    /// <summary>The process a session's pane runs now, asked of Sindri's own tmux server.</summary>
    /// <param name="host">The session.</param>
    /// <param name="cancellationToken">Cancels the question.</param>
    /// <returns>Its process id, or null when the pane is dead, there is no such session or tmux doesn't answer.</returns>
    internal async ValueTask<int?> PanePid(HostRef host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        try
        {
            var asked = await Run(["display-message", "-p", "-t", OptionTarget(host), "#{pane_dead} #{pane_pid}"], cancellationToken, _callBudget).ConfigureAwait(false);
            return asked.ExitCode == 0 && asked.Output.Trim().Split(' ') is ["0", var pid] && int.TryParse(pid, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0 ? id : null;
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

    /// <inheritdoc/>
    public async ValueTask<bool?> Running(HostRef host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        try
        {
            var listed = await Run(["list-panes", "-t", Target(host), "-F", "#{pane_dead}"], cancellationToken, _callBudget).ConfigureAwait(false);
            if (listed.ExitCode != 0)
            {
                return IsGone(listed.Error) ? false : null;   // why: a session tmux can't find has Ended; any other failure is "can't tell", which keeps the tree
            }

            return listed.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is not ["1", ..];
        }
        catch (Win32Exception)
        {
            return false;   // no tmux, so no session runs
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <inheritdoc/>
    public async ValueTask<string?> StartMark(HostRef host, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(host);
        try
        {
            var asked = await Run(["show-options", "-qv", "-t", OptionTarget(host), StartMarkOption], cancellationToken, _callBudget).ConfigureAwait(false);
            return asked.ExitCode == 0 && asked.Output.TrimEnd('\r', '\n') is { Length: > 0 } mark ? mark : null;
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
}
