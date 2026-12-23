using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Mate;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Doctor's word on what a home of its own left on the old shared socket (issue 5792): the run that still uses it, or a Mate
/// that may still run there. No row otherwise.
/// </summary>
/// <param name="choice">The home's own socket and the one this run uses.</param>
/// <param name="home">Sindri's home.</param>
/// <param name="oldSessions">Lists the sessions on the old socket.</param>
internal sealed class LaunchSocketDoctorChecks(LaunchSocketChoice choice, string home, Func<IReadOnlyList<string>> oldSessions) : IDoctorChecks
{
    private const string Id = "launcher:socket";

    public ValueTask<IReadOnlyList<DoctorCheck>> Run(CancellationToken cancellationToken) => ValueTask.FromResult(Rows());

    private IReadOnlyList<DoctorCheck> Rows()
    {
        if (string.Equals(choice.Own, TmuxHostOptions.DefaultSocket, StringComparison.Ordinal))
        {
            return [];
        }

        if (!string.Equals(choice.Used, choice.Own, StringComparison.Ordinal))
        {
            return [new DoctorCheck(Id, CheckState.Warn, $"this run still uses the tmux socket {choice.Used}, which every Sindri home shared: launches of this home are open there", "restart Sindri once they have ended")];
        }

        // why: only a home that has had a Mate can have left one; the session there may also be the default home's, so nothing stops it
        return Directory.Exists(Path.Combine(home, "mate")) && oldSessions().Contains(MateSession.Name, StringComparer.Ordinal)
            ? [new DoctorCheck(Id, CheckState.Warn, $"a Mate runs on the old shared tmux socket; it may be the one this home left, or another home's", $"look at it: tmux -L {TmuxHostOptions.DefaultSocket} attach -r -t ={MateSession.Name}")]
            : [];
    }
}
