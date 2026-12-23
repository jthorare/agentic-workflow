using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Host.Remote;

/// <summary>The one rule for this computer's sleep (issue 5561): 'sindri remote status', 'sindri doctor' and the hold itself all read it.</summary>
/// <param name="scopes">Reads the live profile.</param>
/// <param name="guard">The system's power and sleep.</param>
/// <param name="hold">The hold itself.</param>
internal sealed class SleepPlanner(IServiceScopeFactory scopes, ISleepGuard guard, SleepHoldState hold) : ISleepPlanner
{
    public bool Holding => hold.Current is { Held: true };

    public async ValueTask<SleepPlan> Plan(CancellationToken cancellationToken) =>
        !await Allowed(cancellationToken).ConfigureAwait(false) ? SleepPlan.SwitchedOff
        : !await guard.OnPower(cancellationToken).ConfigureAwait(false) ? SleepPlan.OnBattery
        : guard.CanHold ? SleepPlan.KeptAwake : SleepPlan.NoTool;

    // why: a profile that can't be read has its own message; the default is to stay awake
    private async ValueTask<bool> Allowed(CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var live = await scope.ServiceProvider.GetRequiredService<IApprovedProfile>().Latest(cancellationToken).ConfigureAwait(false);
            return live.IsError || RemoteSettings.StaysAwake(live.Value?.Profile.Remote);
        }
    }
}
