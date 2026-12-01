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

/// <summary>The 'home-sessions' collector (home spec §3.2 'agent-asking'): not written yet.</summary>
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

    public ValueTask<Result<ScheduledResult>> Run(ScheduledRun run, CancellationToken cancellationToken) => throw new NotSupportedException();
}
