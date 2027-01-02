using System.Globalization;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// What holds the worktree of an agent opened on a card or an item (issue 7651): an agent that works in it, a card in work that shows the agent (a message wakes it in this folder), and the profile's
/// wait after its last agent ended. A tree whose pull request merged waits for neither the card nor the time.
/// </summary>
/// <param name="launches">The agents Sindri started.</param>
/// <param name="clock">The time.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class OpenedTreeChecks(ILaunchViews launches, TimeProvider clock)
{
    /// <summary>Why the tree stays, read now.</summary>
    /// <param name="tree">A tree with a <see cref="CardWorktree.Launch"/>.</param>
    /// <param name="merged">Whether its HEAD is the head of a merged pull request.</param>
    /// <param name="facts">What the pass read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The reason, or null; and whether the work in the tree is over.</returns>
    internal async ValueTask<(string? Reason, bool Over)> Holds(CardWorktree tree, bool merged, LocalTreeFacts facts, CancellationToken cancellationToken)
    {
        var read = await launches.Since(DateTimeOffset.MinValue, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return ($"the agents can't be read: {read.Error.Message}", false);
        }

        // why by the folder's name: a later agent can resume in the tree, and the recorded path may go through a link
        var folder = tree.Tree.Path[tree.Tree.Path.LastIndexOf('/')..];
        var users = read.Value.Where(l => l.Id == tree.Launch || l.Folder?.TrimEnd('/').EndsWith(folder, StringComparison.Ordinal) is true).ToList();
        var reason = InWork(users, tree.Launch) ?? (merged ? null : Waiting(users, facts));
        return (reason, reason is null);
    }

    private static string? InWork(List<LaunchRow> users, LaunchId? maker) =>
        !users.Exists(l => l.Id == maker) ? "the agent it was made for is not known"
            : users.Find(static l => l.Live || l.State == LaunchState.Requested) is { } open ? $"the agent {open.Id.Value} that works in it has not ended"
            : null;

    private string? Waiting(List<LaunchRow> users, LocalTreeFacts facts)
    {
        if (users.Exists(l => LaunchReference.Names(l, facts.OpenCards)))
        {
            return "a card in work shows its agent, which a message can wake";
        }

        var until = users.Max(static l => l.Ended?.At ?? l.OutcomeAt ?? l.RequestedAt) + facts.Keep;
        return clock.GetUtcNow() < until
            ? string.Create(CultureInfo.InvariantCulture, $"its agent ended; kept until {until.ToUniversalTime():yyyy-MM-dd HH:mm} UTC")
            : null;
    }
}
