using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Sessions;

/// <summary>
/// Says of a late or failed read of open files or sockets whether a session may be missing for it. These reads give an agent its conversation id and a tmux server
/// its socket, and both are often known another way: from the agent's hook, or from TMUX in its environment. A row that cost no session its name proves nothing.
/// </summary>
internal static class LateReads
{
    internal static void Mark(List<SessionProblem> problems, IReadOnlyList<Candidate> detected, SourcePass pass)
    {
        for (var i = 0; i < problems.Count; i++)
        {
            var harmless = problems[i].Source switch
            {
                ProcessReads.Files => !detected.Any(c => Unnamed(c, pass) || (WithoutSocket(c) is { } server && pass.Missed(ProcessReads.Files, server))),
                "unix-sockets" => !detected.Any(static c => WithoutSocket(c) is not null),
                _ => false,
            };
            problems[i] = problems[i] with { HidesNoSession = harmless };
        }
    }

    // why IdCapture: open files give an id only to an agent whose catalog entry says how to read it from a path
    private static bool Unnamed(Candidate candidate, SourcePass pass) =>
        !candidate.IdKnown && candidate.Agent.IdCapture is not null && pass.Missed(ProcessReads.Files, candidate.Process.Pid);

    private static int? WithoutSocket(Candidate candidate) => candidate.Host.Tmux is { Socket: null } tmux ? tmux.ServerPid : null;
}
