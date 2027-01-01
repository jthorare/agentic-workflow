using Aw.Kernel.Registration;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Mate;

/// <summary>The Mate's agent as the session collector sees it (issue 5966).</summary>
/// <param name="snapshot">The collector's last pass.</param>
/// <param name="home">Where the Mate's folder is.</param>
/// <param name="starts">When this process last started the Mate.</param>
/// <param name="seats">Verifies the agent process in the Mate's terminal when available.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class MateSight(ISessionSnapshot snapshot, ISindriHome home, MateStarts starts, MateSeats? seats = null)
{
    private readonly string _folder = home.Path.TrimEnd('/') + "/" + MateSession.FolderName;

    // Only a process verified in the Mate's terminal can correct a saved provider. A helper may share the folder.
    internal async ValueTask<(MateRecord Record, ObservedSession? Session)> Read(MateRecord record, CancellationToken cancellationToken)
    {
        if (snapshot.Current is not { } pass || pass.ObservedAt < starts.Last)
        {
            return (record, null);
        }

        var live = seats is null ? null : await seats.Now(cancellationToken).ConfigureAwait(false);
        var session = live?.Session ?? InFolder(pass, record);
        if (session?.Ref is not { } seen)
        {
            return (record, null);
        }

        var current = record.Agent == seen.Provider ? record : record with { Agent = seen.Provider, Model = null, Effort = null, Picked = false };
        return (current with { Conversation = seen.Id }, session);
    }

    private ObservedSession? InFolder(SessionSnapshot pass, MateRecord record) => pass.Sessions
        .Where(s => s.IdKnown && (record.Agent is null || s.Ref.Provider == record.Agent)
            && string.Equals(s.Cwd?.TrimEnd('/'), _folder, StringComparison.Ordinal) && OnTheMatesHost(s))
        .OrderByDescending(static s => s.StartedAt ?? s.Since)
        .FirstOrDefault();

    // Another agent opened in the Mate's folder is not the Mate: a session that tmux reports must be the Mate's own. One without tmux facts (Rex) passes.
    private static bool OnTheMatesHost(ObservedSession session) =>
        session.Host.Tmux?.Session is not { } name || string.Equals(name, MateSession.Name, StringComparison.Ordinal);
}
