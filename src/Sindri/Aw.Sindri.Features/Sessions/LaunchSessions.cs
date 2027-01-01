using System.Collections.Concurrent;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Sessions;

/// <summary>
/// Joins a launch's process to the state file of the session Sindri gave that launch, for a hook that couldn't read its agent's pid (a sandboxed launch, #7564).
/// A launch's id never changes, so a found one is read once.
/// </summary>
internal sealed class LaunchSessions(ILaunchViews views)
{
    private readonly ConcurrentDictionary<LaunchId, (AgentId Agent, SessionId Session)> _known = new();

    /// <summary>The pass's candidates, each joined launch with its session's id and state file. Two unnamed processes of one launch can't be told apart, so neither joins.</summary>
    /// <param name="found">The pass.</param>
    /// <param name="cancellationToken">Cancels the reads of the launch rows.</param>
    /// <returns>The candidates.</returns>
    internal async ValueTask<IReadOnlyList<Candidate>> Join(Discovered found, CancellationToken cancellationToken)
    {
        if (found.Pidless.Count == 0)
        {
            return found.Candidates;
        }

        var joined = found.Candidates.ToList();
        foreach (var (at, launch) in Alone(joined, found.OldHooks))
        {
            var candidate = joined[at];
            if (await Of(launch, candidate.Agent.Id, cancellationToken).ConfigureAwait(false) is { } session && Takes(joined, candidate, session))
            {
                joined[at] = With(candidate, session, found);
            }
        }

        return joined;
    }

    // the places of the processes that nothing named and that are the only such one of their launch and agent, the newest start first: where an old and a resumed
    // process of one session overlap, the resumed one takes it. With old state files, a process that has its id was named by one of them
    private static List<(int At, LaunchId Launch)> Alone(List<Candidate> candidates, bool oldHooks) =>
    [
        .. candidates
            .Select(static (c, at) => (Candidate: c, At: at, Launch: LaunchOf(c.Environment)))
            .Where(p => p.Launch is not null && p.Candidate is { Record: null, Hook: null, Process.StartedAt: not null } && !(oldHooks && p.Candidate.IdKnown))
            .GroupBy(static p => (Launch: p.Launch.GetValueOrDefault(), p.Candidate.Agent.Id))
            .Where(static g => g.Take(2).Count() == 1)
            .Select(static g => (g.First().At, g.Key.Launch))
            .OrderByDescending(p => candidates[p.At].Process.StartedAt),
    ];

    // a process that names another session than the row's keeps its own (a Codex's rollout after '/new'), and no session is listed twice
    private static bool Takes(List<Candidate> candidates, Candidate mine, SessionId session) =>
        (!mine.IdKnown || mine.Session.Equals(session)) && !candidates.Exists(c =>
            c.IdKnown && c.Process.Pid != mine.Process.Pid && c.Agent.Id.Equals(mine.Agent.Id) && c.Session.Equals(session));

    private static Candidate With(Candidate candidate, SessionId session, Discovered found)
    {
        if (SessionLiveness.Launched(found.Pidless.Where(h => h.Provider.Equals(candidate.Agent.Id)), candidate.Process, session) is not { } file)
        {
            return candidate;
        }

        return candidate with
        {
            Session = session,
            IdKnown = true,
            Hook = found.OldHooks ? null : file,   // a file that was not read again keeps the name, not the state
            Cwd = file.Cwd ?? candidate.Cwd,
            TranscriptHint = file.Transcript ?? candidate.TranscriptHint,
        };
    }

    private static LaunchId? LaunchOf(IReadOnlyDictionary<string, string> environment) =>
        environment.TryGetValue("AW_SINDRI_LAUNCH", out var text) && LaunchId.TryFrom(text, out var launch) ? launch : null;

    private async ValueTask<SessionId?> Of(LaunchId launch, AgentId agent, CancellationToken cancellationToken)
    {
        if (!_known.TryGetValue(launch, out var known))
        {
            var read = await views.Get(launch, cancellationToken).ConfigureAwait(false);
            if (read is not { IsSuccess: true, Value: { ResumableId: { } id } row })
            {
                return null;
            }

            known = _known.GetOrAdd(launch, (row.Target, id));
        }

        return known.Agent.Equals(agent) ? known.Session : null;
    }
}
