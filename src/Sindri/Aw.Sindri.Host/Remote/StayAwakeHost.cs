using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// Keeps the computer from idle sleep while its remote port is open and it is on power, so the owner's phone can reach it (issue 5561). On battery, with the port
/// closed, or with 'remote.stayAwake: false' in the profile, it holds nothing. It looks every <see cref="Every"/>, so a change is followed within that time.
/// </summary>
/// <param name="scopes">Reads the live profile.</param>
/// <param name="listener">The remote port.</param>
/// <param name="guard">The system's power and sleep.</param>
/// <param name="clock">Paces the looks.</param>
/// <param name="log">Says when it starts and stops holding.</param>
internal sealed partial class StayAwakeHost(IServiceScopeFactory scopes, IRemoteListener listener, ISleepGuard guard, TimeProvider clock, ILogger<StayAwakeHost> log) : BackgroundService
{
    internal static readonly TimeSpan Every = TimeSpan.FromSeconds(30);

    private ISleepHold? _hold;
    private bool _noTool;

    /// <summary>One look: starts, keeps or ends the hold.</summary>
    /// <param name="cancellationToken">Stops the look.</param>
    /// <returns>The work.</returns>
    internal async Task Look(CancellationToken cancellationToken)
    {
        var wanted = listener.Listening && await Allowed(cancellationToken).ConfigureAwait(false) && await guard.OnPower(cancellationToken).ConfigureAwait(false);
        if (!wanted)
        {
            End();
            return;
        }

        if (_hold is { Held: true })
        {
            return;
        }

        _hold?.Dispose();   // the tool ended by itself: ask again
        _hold = guard.Hold();
        if (_hold is not null)
        {
            LogHolds(log);
        }
        else if (!_noTool)
        {
            _noTool = true;
            LogNoTool(log);
        }
    }

    public override void Dispose()
    {
        _hold?.Dispose();
        _hold = null;
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every, clock);
        try
        {
            do
            {
                await Look(stoppingToken).ConfigureAwait(false);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // serve is stopping
        }
        finally
        {
            End();
        }
    }

    private void End()
    {
        if (_hold is null)
        {
            return;
        }

        _hold.Dispose();
        _hold = null;
        LogLetsGo(log);
    }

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

    [LoggerMessage(Level = LogLevel.Information, Message = "keeping this computer from idle sleep while remote access is on and it is on power (turn this off: sindri profile set remote.stayAwake false)")]
    private static partial void LogHolds(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "this computer may sleep when idle again")]
    private static partial void LogLetsGo(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "this system has no caffeinate or systemd-inhibit, so it may sleep while remote access is on")]
    private static partial void LogNoTool(ILogger logger);
}
