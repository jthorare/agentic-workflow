using Aw.Sindri.Core.Billing;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.ModelPicks;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.ExtraUsage;

/// <summary>Puts a name and the possible fallback beside an ask.</summary>
/// <param name="snapshot">The live sessions.</param>
/// <param name="facts">The names of cards and workflows.</param>
/// <param name="picks">Whether another agent can take a launch over.</param>
internal sealed class ExtraUsageRows(ISessionSnapshot snapshot, LaunchFacts facts, SessionPicks picks)
{
    /// <summary>The row of an ask.</summary>
    /// <param name="ask">The ask.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The row.</returns>
    internal async ValueTask<ExtraUsageRow> Of(ExtraUsageAsk ask, CancellationToken cancellationToken)
    {
        var session = snapshot.Current?.Sessions.FirstOrDefault(s => s.LaunchId == ask.Launch);
        var steps = await facts.Steps([ask.Launch], cancellationToken).ConfigureAwait(false);
        var names = await facts.Names(steps, cancellationToken).ConfigureAwait(false);
        var pick = await picks.Of(ask.Launch, cancellationToken).ConfigureAwait(false);
        var reference = session?.Ref.ToString();
        return new ExtraUsageRow(ask.Launch, reference, names.GetValueOrDefault(ask.Launch) ?? session?.Title ?? reference ?? ask.Launch.Value,
            ask.State, ask.NeededMicroUsd, ask.MaxMicroUsd, ask.AskedAt, ask.ExpiresAt, pick.LockedBy);
    }
}
