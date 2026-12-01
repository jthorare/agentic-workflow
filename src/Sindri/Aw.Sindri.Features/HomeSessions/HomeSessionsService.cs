using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeWrites;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Features.HomeSessions;

/// <summary>
/// The 'home-sessions' collector (home spec §3.2 'agent-asking'): each minute it reads the session snapshot and raises a Home row for every session that is asking,
/// and clears the row of one that stopped. A row never carries what the session asked. When aw-meta can't be read the rows have no edges and the pass is still ok.
/// </summary>
/// <param name="sessions">The session snapshot.</param>
/// <param name="team">Reads aw-meta.</param>
/// <param name="repos">Names the team's repository.</param>
/// <param name="view">The Home rows this collector raised before.</param>
/// <param name="writer">Appends the pass's events.</param>
/// <param name="scrubber">Scrubs names before they reach a row.</param>
/// <param name="clock">The read time each row's source carries.</param>
internal sealed class HomeSessionsService(ISessionSnapshot sessions, IMetaTeamReader team, IForgeRepos repos, IHomeViewReader view, HomeRowWriter writer, ITextScrubber scrubber, TimeProvider clock) : IScheduledService
{
    /// <summary>What the service does, as GET /sindri/services says it.</summary>
    public const string Description = "Puts each agent session that is asking you something on Home, and takes it off when it stops asking.";

    internal static ServiceName ServiceId { get; } = ServiceName.From(HomeSessionRows.SourceName);

    /// <summary>Runs without a profile entry, every minute.</summary>
    internal static BuiltInService BuiltIn { get; } = new(ServiceId, new Cadence(TimeSpan.FromMinutes(1)), Description);

    public ServiceName Identity() => ServiceId;

    public async ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (sessions.Current is not { } snapshot)
        {
            return new ScheduledResult(Idle: true, "ok: no session pass yet");   // why: before the first collector pass nothing is known, so the rows already raised stay
        }

        var held = await HomeHeldRows.Of(view, HomeSessionRows.SourceName, HomeSessionRows.Kinds, cancellationToken).ConfigureAwait(false);
        if (held.IsError)
        {
            return held.Error;
        }

        var (read, repo) = await ReadTeam(snapshot, cancellationToken).ConfigureAwait(false);
        var plan = HomeReconcile.Plan(HomeSessionRows.From(snapshot, read, repo, clock.GetUtcNow(), scrubber), held.Value);
        if (plan.IsEmpty)
        {
            return ScheduledResult.Quiet;
        }

        var written = await writer.Write(plan, run, cancellationToken).ConfigureAwait(false);
        return written.IsError
            ? written.Error
            : new ScheduledResult(Idle: false, string.Create(CultureInfo.InvariantCulture, $"ok: {plan.Raised.Count} raised, {plan.Changed.Count} changed, {plan.Cleared.Count} cleared"));
    }

    // why: aw-meta runs only when an asking session names a lane, so a box without lanes never starts it
    private async ValueTask<(MetaTeamRead? Read, string? Repo)> ReadTeam(SessionSnapshot snapshot, CancellationToken cancellationToken)
    {
        if (!snapshot.Sessions.Any(static s => s.State == SessionState.Asking && s.Lane is not null))
        {
            return (null, null);
        }

        var read = await team.Read(cancellationToken).ConfigureAwait(false);
        if (read.Unavailable is not null || read.RepoDirectory is not { } directory)
        {
            return (read, null);
        }

        var repo = await repos.OfWorkspace(directory, cancellationToken).ConfigureAwait(false);
        return (read, repo.IsError ? null : $"{repo.Value.Owner}/{repo.Value.Name}");
    }
}
