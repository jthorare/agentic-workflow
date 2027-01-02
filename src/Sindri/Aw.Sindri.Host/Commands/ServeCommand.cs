using System.Globalization;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.RetireInstancesOnStart;
using Aw.Sindri.Features.StartProcess;
using Aw.Sindri.Features.StopProcess;
using Aw.Sindri.Host.Registration;
using Aw.Sindri.Host.Server;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri serve': the control plane in the foreground (what bare 'sindri' starts detached, and what launchd will keep
/// alive). It chooses the port and checks its loopback listener is configured (nothing is bound yet), then takes the
/// lease, so a second serve is refused before it binds the port; then it listens, records the endpoint, and runs until a
/// stop request, SIGTERM/SIGINT or a lost lease. A failure to listen records the stop, releases the lease and stops what had started. SIGHUP is
/// ignored so closing the terminal doesn't stop it. Once the lease is taken (so a refused second serve never replaces the
/// running one's token) it mints the per-start human token, and the stop removes it beside control.json (only while it is still this start's token); serve drops it again on the way out for a stop that had no lease or whose removal failed. Every
/// in-process call runs as the caller 'service:host', the only place that caller is set (API spec §2.1).
/// </summary>
internal static class ServeCommand
{
    /// <summary>Takes another session's marks out of this process (issue 6944): the one that started Sindri is not the one any child works for.</summary>
    internal static void DropSessionMarks()
    {
        foreach (var name in SessionMarks.Of([.. Environment.GetEnvironmentVariables().Keys.Cast<string>()]))
        {
            Environment.SetEnvironmentVariable(name, value: null);
        }
    }

    internal static async Task<int> Run(Func<string, string?> environment, TimeProvider clock, TextWriter error, Action<IServiceCollection>? configure = null, ShutdownDeadline? lastResort = null)
    {
        using var hangup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, static c => c.Cancel = true);
        if (environment(LoopbackBinding.PortVariable) is { Length: > 0 } asked && !IsPort(asked))
        {
            await error.WriteLineAsync($"{SindriErrors.InvalidInput.Code} {LoopbackBinding.PortVariable}='{asked}' isn't a port number "
                + "(fix: set it to 0..65535, or unset it to use the profile's api.port)").ConfigureAwait(false);
            return 2;
        }

        string? proxyRefusal = null;
        var app = LoopbackBinding.Build([], environment, clock, services =>
        {
            proxyRefusal = Composition.RegisterProxy(services.AddSindriServe(), environment);
            configure?.Invoke(services);   // tests only: Program passes nothing
        });
        await using (app.ConfigureAwait(false))
        {
            if (proxyRefusal is not null)
            {
                await error.WriteLineAsync(proxyRefusal).ConfigureAwait(false);
                return 2;
            }

            _ = Pipeline.Configure(app);
            var code = await Serve(app, environment, error, lastResort).ConfigureAwait(false);
            lastResort?.Step = "disposing the services";
            return code;
        }
    }

    /// <summary>Picks the port, takes the lease, mints the token, listens and runs until stopped.</summary>
    private static async Task<int> Serve(WebApplication app, Func<string, string?> environment, TextWriter error, ShutdownDeadline? lastResort)
    {
        var port = app.Services.GetRequiredService<ServePort>();
        _ = await port.Listen(environment(LoopbackBinding.PortVariable), CancellationToken.None).ConfigureAwait(false);
        if (port.Chosen is null)   // checked before the lease is taken; ServeListenerCheck is the backstop at start
        {
            await error.WriteLineAsync($"{SindriErrors.PortInUse.Code} serve chose no port, so it has no loopback listener and won't start "
                + "(fix: report it; it is a bug)").ConfigureAwait(false);
            return 2;
        }

        var started = await Call<StartProcessRequest, StartProcessResponse>(app, new StartProcessRequest()).ConfigureAwait(false);
        if (started.IsError)
        {
            await error.WriteLineAsync($"{started.Error.Code} {started.Error.Message}").ConfigureAwait(false);
            return started.Error.Code == SindriErrors.LeaseHeld.Code ? 1 : 2;
        }

        if (!await MintToken(app, error).ConfigureAwait(false) || !await Listen(app, error).ConfigureAwait(false))
        {
            return 2;
        }

        return await RunUntilStopped(app, started.Value, lastResort).ConfigureAwait(false);
    }

    /// <summary>Removes the old approved-snapshot folder once, after its ledger note (#2258 PR 1); best effort, since a leftover folder harms nothing.</summary>
    private static async Task RemoveOldApprovals(WebApplication app, TextWriter error)
    {
        using (app.Services.GetRequiredService<ICallerContextAccessor>().EnterService("host"))
        {
            var removed = await app.Services.GetRequiredService<IOldApprovalsCleanup>().Run(CancellationToken.None).ConfigureAwait(false);
            if (removed.IsError)
            {
                await error.WriteLineAsync($"{removed.Error.Code} warning: {removed.Error.Message}").ConfigureAwait(false);   // the start goes on: a leftover folder harms nothing
            }
        }
    }

    /// <summary>Mints this start's human token and holds it; on failure records the stop and releases the lease.</summary>
    private static async Task<bool> MintToken(WebApplication app, TextWriter error)
    {
        await RemoveOldApprovals(app, error).ConfigureAwait(false);   // the lease is held by now
        var minted = await app.Services.GetRequiredService<IHumanTokenStore>().Mint(CancellationToken.None).ConfigureAwait(false);
        if (minted.IsError)
        {
            _ = await Call<StopProcessRequest, StopProcessResponse>(app, new StopProcessRequest(StopReason.ListenFailed)).ConfigureAwait(false);
            await error.WriteLineAsync($"{minted.Error.Code} serve couldn't write the human token: {minted.Error.Message}").ConfigureAwait(false);
            return false;
        }

        app.Services.GetRequiredService<HeldHumanToken>().Hold(minted.Value);
        _ = await Call<RetireInstancesOnStartRequest, RetireInstancesOnStartResponse>(app, new RetireInstancesOnStartRequest()).ConfigureAwait(false);   // best effort: the notes are history, never a reason not to serve
        return true;
    }

    private static async Task<bool> Listen(WebApplication app, TextWriter error)
    {
        try
        {
            await app.StartAsync(CancellationToken.None).ConfigureAwait(false);
            return true;
        }
        catch (Exception e) when (e is IOException or SocketException)   // taken, privileged or refused
        {
            _ = await Call<StopProcessRequest, StopProcessResponse>(app, new StopProcessRequest(StopReason.PortInUse)).ConfigureAwait(false);
            await error.WriteLineAsync($"{SindriErrors.PortInUse.Code} {e.Message} (fix: free the port, or set AW_SINDRI_PORT)").ConfigureAwait(false);
            await StopWhatStarted(app, error).ConfigureAwait(false);
            return false;
        }
        catch (Exception e)   // a hosted service refused to start (ServeListenerCheck among them): never leave the lease held
        {
            _ = await Call<StopProcessRequest, StopProcessResponse>(app, new StopProcessRequest(StopReason.ListenFailed)).ConfigureAwait(false);
            await error.WriteLineAsync($"{SindriErrors.PortInUse.Code} serve couldn't start listening: {e.Message} (fix: see the log above; run sindri doctor)").ConfigureAwait(false);
            await StopWhatStarted(app, error).ConfigureAwait(false);
            return false;
        }
    }

    /// <summary>Stops the hosted services a failed start had already started, so none goes on writing into the home (#6949); bounded, and a failure to stop is only logged.</summary>
    private static async Task StopWhatStarted(WebApplication app, TextWriter error)
    {
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            await app.StopAsync(bound.Token).ConfigureAwait(false);
        }
        catch (Exception e)   // the start already failed: its message and exit code stand
        {
            await error.WriteLineAsync($"sindri: stopping after the failed start also failed: {e.Message}").ConfigureAwait(false);
        }
    }

    private static async Task<int> RunUntilStopped(WebApplication app, StartProcessResponse started, ShutdownDeadline? lastResort)
    {
        var grant = started.Grant;
        var shutdown = app.Services.GetRequiredService<ProcessShutdown>();
        using var either = CancellationTokenSource.CreateLinkedTokenSource(shutdown.Stopping, app.Lifetime.ApplicationStopping);

        var runtime = app.Services.GetRequiredService<TemporalRuntime>();
        using var working = CancellationTokenSource.CreateLinkedTokenSource(either.Token);

        // the Temporal watch runs the worker on the dev server, and starts a server that died again, until serve stops; it stops before the lease goes
        var worker = started.Temporal is { } temporal
            ? app.Services.GetRequiredService<TemporalWatch>().Run(temporal, grant.Holder.Pid, working.Token)
            : Task.CompletedTask;
        runtime.Track(worker, working.Cancel);   // StopProcess waits for it before it stops the dev server

        // written once the worker is tracked: a client that finds control.json can stop serve, and that stop waits for it
        var endpoints = app.Services.GetRequiredService<IEndpointFile>();
        var url = new Uri(app.Urls.First());
        var endpoint = new ControlEndpoint(url, grant.Holder.Pid, grant.Epoch) { Temporal = started.Temporal };   // the dev server's pid and ports
        _ = await endpoints.Write(endpoint, CancellationToken.None).ConfigureAwait(false);
        try
        {
            await Task.Delay(Timeout.Infinite, either.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // a stop request, a signal or a lost lease
        }

        return await Shutdown(app, endpoints, grant.Holder.Pid, lastResort).ConfigureAwait(false);
    }

    private static async Task<int> Shutdown(WebApplication app, IEndpointFile endpoints, int pid, ShutdownDeadline? lastResort)
    {
        var runtime = app.Services.GetRequiredService<TemporalRuntime>();
        await runtime.WaitForWorker(CancellationToken.None).ConfigureAwait(false);   // bounded, and a worker fault is the worker's to log
        await EndLaunchedSessions(app).ConfigureAwait(false);   // the sessions a stop ends (issue 6025) end, each recorded, before the record and the lease go; a stop request has ended them already

        if (app.Services.GetRequiredService<HeldLease>().Owned is not null)
        {
            _ = await Call<StopProcessRequest, StopProcessResponse>(app, new StopProcessRequest(StopReason.Signal)).ConfigureAwait(false);
        }

        // StopProcess removes the record before releasing the lease; this catches the rest: a lost lease, a stop with no grant, or a stop whose removal failed
        _ = await endpoints.Remove(pid, CancellationToken.None).ConfigureAwait(false);
        await DropToken(app).ConfigureAwait(false);
        if (lastResort is not null)
        {
            lastResort.Step = "stopping the hosted services";
            // issue 7156. Only here, on the way out: the record and the token are gone and no new client finds this process. A stop request may still be
            // releasing the lease; a lease that is never released runs out, as after a crash, and every store write is one SQLite transaction
            lastResort.Arm(app.Services.GetRequiredService<IExitCode>().Code);
        }

        await app.StopAsync(CancellationToken.None).ConfigureAwait(false);
        return app.Services.GetRequiredService<IExitCode>().Code;
    }

    /// <summary>Ends the sessions on the sindri-launch tmux socket that a stop ends (issue 6025: the sandboxed ones, or all under 'launch.keepOnStop: false'); the others go on (bounded; a failure is logged, never fatal).</summary>
    private static async Task EndLaunchedSessions(WebApplication app)
    {
        using var bound = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try
        {
            using (app.Services.GetRequiredService<ICallerContextAccessor>().EnterService("host"))
            {
                var left = await End(app, bound.Token).ConfigureAwait(false);
                if (left.Count > 0)
                {
                    await Console.Error.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"sindri: {left.Count} launched session(s) could not be ended on stop: {string.Join(", ", left.Select(static l => l.Launch))}")).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException)
        {
            await Console.Error.WriteLineAsync("sindri: ending the launched sessions overran 20 s; the heartbeat sweep marks the rest lost").ConfigureAwait(false);
        }
    }

    private static async Task<IReadOnlyList<(LaunchId Launch, bool Running)>> End(WebApplication app, CancellationToken cancellationToken)
    {
        var scope = app.Services.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            return await scope.ServiceProvider.GetRequiredService<SessionsToEnd>().End(agents: false, app.Services.GetRequiredService<ILaunchShutdown>(), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Forgets this start's token and removes its file if it still holds this start's token (like control.json: a
    /// serve that lost its lease leaves its successor's token alone).
    /// </summary>
    private static async Task DropToken(WebApplication app)
    {
        var held = app.Services.GetRequiredService<HeldHumanToken>();
        var mine = held.Current;
        held.Clear();
        if (mine is not null)
        {
            _ = await app.Services.GetRequiredService<IHumanTokenStore>().Remove(mine, CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>Runs one service in its own scope as the caller 'service:host'.</summary>
    private static async Task<Kernel.Result<TRes>> Call<TReq, TRes>(WebApplication app, TReq request)
        where TReq : notnull
    {
        using (app.Services.GetRequiredService<ICallerContextAccessor>().EnterService("host"))
        {
            var scope = app.Services.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                return await scope.ServiceProvider.GetRequiredService<IService<TReq, TRes>>().Handle(request, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private static bool IsPort(string text) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port <= 65535;
}
