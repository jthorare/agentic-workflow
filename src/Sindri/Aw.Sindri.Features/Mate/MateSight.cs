using Aw.Kernel.Registration;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Mate;

/// <summary>The Mate's agent as the session collector sees it (issue 5966).</summary>
/// <param name="snapshot">The collector's last pass.</param>
/// <param name="home">Where the Mate's folder is.</param>
/// <param name="starts">When this process last started the Mate.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class MateSight(ISessionSnapshot snapshot, ISindriHome home, MateStarts starts)
{
    private readonly string _folder = home.Path.TrimEnd('/') + "/" + MateSession.FolderName;

    /// <summary>The newest session whose working directory is the Mate's folder and whose id is the agent's own.</summary>
    /// <returns>The session; null when there is none.</returns>
    // why: a pass from before the last start may still list the session that start replaced, and its conversation must not be saved again
    internal ObservedSession? Seen() => snapshot.Current is not { } pass || pass.ObservedAt < starts.Last ? null : pass.Sessions
        .Where(s => s.IdKnown && string.Equals(s.Cwd?.TrimEnd('/'), _folder, StringComparison.Ordinal) && OnTheMatesHost(s))
        .OrderByDescending(static s => s.StartedAt ?? s.Since)
        .FirstOrDefault();

    // Another agent opened in the Mate's folder is not the Mate: a session that tmux reports must be the Mate's own. One without tmux facts (Rex) passes.
    private static bool OnTheMatesHost(ObservedSession session) =>
        session.Host.Tmux?.Session is not { } name || string.Equals(name, MateSession.Name, StringComparison.Ordinal);
}
