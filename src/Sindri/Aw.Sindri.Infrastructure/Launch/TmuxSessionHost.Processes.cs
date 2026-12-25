using System.Globalization;

namespace Aw.Sindri.Infrastructure.Launch;

// What a session started (issue 6289): kill-session only tells the pane's program, and an agent's tools put commands in groups of their own.
internal sealed partial class TmuxSessionHost
{
    private static readonly TimeSpan _collectBudget = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    // The processes under the session's live panes, read before the session is ended; null when there are none to find.
    private async ValueTask<SessionProcessTree?> Processes(string name, string target, CancellationToken cancellationToken)
    {
        // why: a budget of its own, so many slow reads can't use up the caller's time and leave the session unkilled
        using var budget = new CancellationTokenSource(_collectBudget, _clock);
        using var collect = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, budget.Token);
        var pids = await PanePids(name, target, collect.Token, cancellationToken).ConfigureAwait(false);
        if (pids.Count == 0)
        {
            return null;
        }

        var tree = SessionProcessTree.Under(_processes, pids, _clock, collect.Token);
        if (tree is null)
        {
            Warn($"the processes of {name} could not be read; only the session itself is ended");
        }

        return tree;
    }

    // why: live panes only: a dead pane's pid may belong to another process by now
    private async ValueTask<List<int>> PanePids(string name, string target, CancellationToken collect, CancellationToken caller)
    {
        try
        {
            var panes = await Run(["list-panes", "-s", "-t", target, "-F", "#{pane_dead} #{pane_pid}"], collect, _callBudget).ConfigureAwait(false);
            if (panes.ExitCode == 0)
            {
                return LivePanes(panes.Output);
            }

            if (!IsGone(panes.Error))
            {
                Warn($"tmux could not list the panes of {name}; only the session itself is ended");
            }
        }
        catch (OperationCanceledException) when (!caller.IsCancellationRequested)
        {
            Warn($"tmux did not list the panes of {name}; only the session itself is ended");
        }

        return [];
    }

    private static List<int> LivePanes(string output)
    {
        List<int> pids = [];
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith("0 ", StringComparison.Ordinal) && int.TryParse(line.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out var pid))
            {
                pids.Add(pid);
            }
        }

        return pids;
    }

    private void Warn(string message) => warn?.Invoke(message);
}
