using Aw.Kernel;
using Aw.Sindri.Contracts.Context.Http;
using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Host.Daemon;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// Bare 'sindri' and 'sindri --headless' (factory addendum §17.29.1): start the control plane if it isn't running
/// (detached, through the launcher), open the app unless headless (<paramref name="openUi"/> is null), then print the
/// banner and the summary. Exit 1 when the profile needs approval, so a script sees the attention; the app never changes
/// the exit code. From an ssh login (<paramref name="ssh"/>) serve goes to the owner's login session where the system has one. The start wait runs on the injected clock: up to <see cref="Budget"/>, probing every <see cref="Poll"/>.
/// </summary>
internal sealed class StartCommand(IControlPlaneProbe probe, IControlPlaneLauncher launcher, ControlPlaneClient client, Output output, TimeProvider clock,
    Func<string>? openUi = null, SshStart? ssh = null)
{
    private const string HeldBack = "sindri: serve runs in macOS's background class, so it answers slowly while this Mac is busy. What started it "
        + "holds its children there and Sindri can't lift that; run 'sindri restart' from a terminal.";
    private const string SlowStart = "sindri: this command runs in macOS's background class, which makes a start far slower and may be why "
        + "it failed; run 'sindri' from a terminal.";

    /// <summary>How long a start waits for the control plane to answer: a loaded box (CI, a cold disk) can take well over 10 s to bind. A serve that exited ends the wait at once, so a long budget never hides a dead one.</summary>
    internal static readonly TimeSpan Budget = TimeSpan.FromSeconds(120);

    /// <summary>How often the start wait probes.</summary>
    internal static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(200);

    internal async Task<int> Run(CancellationToken ct)
    {
        await output.Out.WriteLineAsync(Banner.Text).ConfigureAwait(false);
        var found = await FindOrLaunch(ct).ConfigureAwait(false);
        if (found.IsError)
        {
            return await output.Error(found.Error).ConfigureAwait(false);
        }

        var status = await client.Get<GetStatusResponse>(SindriRoutes.Status, ct).ConfigureAwait(false);
        if (status.IsError)
        {
            return await output.Error(status.Error).ConfigureAwait(false);
        }

        return await Report(status.Value.Value, found.Value.Endpoint).ConfigureAwait(false);
    }

    /// <summary>Opens the app (unless headless) and prints the summary; the exit code is 1 when the profile has a problem.</summary>
    internal Task<int> Report(GetStatusResponse status, ControlEndpoint endpoint)
    {
        var ui = openUi?.Invoke();
        return output.Text(SummaryText.Render(status, endpoint, ui), status.Profile is { Problem: not null, ProblemKind: not "missing" } ? 1 : 0);
    }

    /// <summary>
    /// The running control plane, or the one this call starts. It launches only when nothing runs (SND-API-001), and
    /// one that answers late (SND-API-002) is reported as it is. A child that exits with SND-LEASE-001 lost the lease to a concurrent start, so polling goes
    /// on until the deadline for the winner to answer.
    /// </summary>
    internal Task<Result<(ControlEndpoint Endpoint, Ping Ping)>> FindOrLaunch(CancellationToken ct) => Find(launch: true, ct);

    /// <summary>
    /// Before a command that needs the control plane (API spec §7): null when it runs, or once this call started it;
    /// otherwise the error to print. It starts it only when <paramref name="launch"/> (no --no-start).
    /// </summary>
    /// <param name="launch">False for --no-start.</param>
    /// <param name="ct">Cancels the wait.</param>
    /// <returns>Null, or the error.</returns>
    internal async Task<Error?> EnsureRunning(bool launch, CancellationToken ct)
    {
        var found = await Find(launch, ct).ConfigureAwait(false);
        return found.IsError ? found.Error : null;
    }

    private async Task<Result<(ControlEndpoint Endpoint, Ping Ping)>> Find(bool launch, CancellationToken ct)
    {
        if (client.SettingRefusal is { } refused)
        {
            return refused;   // a malformed setting is refused before a start launches anything
        }

        var found = await probe.Check(ct).ConfigureAwait(false);
        if (found.IsSuccess)
        {
            client.Remember(found.Value);   // the call that follows doesn't ping again (#3727)
            return found;
        }

        if (found.Error.Code != SindriErrors.NotRunning.Code)
        {
            return found;
        }

        if (!launch)
        {
            return found;
        }

        var started = await Launch(ct).ConfigureAwait(false);
        var pid = started.IsSuccess ? started.Value.Ping.Pid : Environment.ProcessId;   // a failed start leaves no serve to ask
        if (await launcher.InBackground(pid, ct).ConfigureAwait(false))
        {
            await output.Notice(started.IsSuccess ? HeldBack : SlowStart).ConfigureAwait(false);
        }

        return started;
    }

    private async Task<Result<(ControlEndpoint Endpoint, Ping Ping)>> Launch(CancellationToken ct)
    {
        var launched = await StartServe(ct).ConfigureAwait(false);
        if (launched.IsError)
        {
            return launched.Error;
        }

        using var first = launched.Value;
        var child = first;
        var deadline = clock.GetUtcNow() + Budget;
        while (clock.GetUtcNow() < deadline)
        {
            await Task.Delay(Poll, clock, ct).ConfigureAwait(false);
            var found = await probe.Check(ct).ConfigureAwait(false);
            if (found.IsSuccess)
            {
                client.Remember(found.Value);
                return found;
            }

            if (await Replacement(child, ct).ConfigureAwait(false) is { } again)
            {
                if (again.IsError)
                {
                    return again.Error;
                }

                child = again.Value;
                continue;
            }

            if (child.HasExited && !child.LastError().StartsWith(SindriErrors.LeaseHeld.Code, StringComparison.Ordinal))
            {
                return SindriErrors.StartFailed.With($"'sindri serve' exited: {child.LastError()} (log: {child.LogPath})");
            }
        }

        var exited = child.HasExited ? $": the started one exited with {child.LastError()}" : string.Empty;   // a lost race names the holder that never answered
        return SindriErrors.StartFailed.With(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"'sindri serve' didn't answer within {Budget.TotalSeconds:0} s{exited} (log: {child.LogPath})"));
    }

    // why: a job that was running already and is gone now was a serve that was still stopping, not another start's: load it now
    private async Task<Result<ILaunchedProcess>?> Replacement(ILaunchedProcess child, CancellationToken ct) =>
        child is LoginJob { Found: true, HasExited: true } ? await StartServe(ct).ConfigureAwait(false) : null;

    private async Task<Result<ILaunchedProcess>> StartServe(CancellationToken ct)
    {
        if (ssh is null)
        {
            return launcher.Launch();
        }

        if (await ssh.InLoginSession(ct).ConfigureAwait(false) is { } job)
        {
            return job;
        }

        if (await ssh.Warning(ct).ConfigureAwait(false) is { } warning)
        {
            await output.Notice(warning).ConfigureAwait(false);
        }

        return launcher.Launch();
    }
}
