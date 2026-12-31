using System.Globalization;
using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Contracts.Setup.Http;
using Aw.Sindri.Core;
using CommandAccepted = Aw.Sindri.Contracts.Home.Http.CommandAccepted;
using HealthWord = Aw.Sindri.Contracts.Setup.Http.HealthWord;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// The client verbs. status, stop, profile approve and views rebuild call the running control plane's API; profile validate and doctor
/// run the same handlers in this process, read-only, so they work while it is down.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="probe">Finds the running control plane.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="scope">The scope the local verbs resolve their handlers from.</param>
/// <param name="ensureRunning">Starts the control plane before a human's command, or names why not (API spec §7); null: never start it.</param>
/// <param name="stdoutIsTerminal">Whether stdout is a terminal; the default asks the console. Only a terminal gets doctor's 'still going' lines.</param>
internal sealed partial class Verbs(ControlPlaneClient client, Core.Control.IControlPlaneProbe probe, Output output, IServiceProvider scope,
    Func<CancellationToken, Task<Kernel.Error?>>? ensureRunning = null, Func<bool>? stdoutIsTerminal = null)
{
    internal async Task<int> Status(bool json, CancellationToken ct)
    {
        var found = await probe.Check(ct).ConfigureAwait(false);
        var status = found.IsError ? found.Error : await client.Get<GetStatusResponse>(SindriRoutes.Status, ct).ConfigureAwait(false);
        if (status.IsError)
        {
            var error = status.Error.Code == SindriErrors.NotRunning.Code ? status.Error with { Message = "not running: " + status.Error.Message } : status.Error;
            return await output.Error(error).ConfigureAwait(false);
        }

        var code = StatusExitCode(status.Value.Value);
        return json
            ? await output.Raw(status.Value.Body, code).ConfigureAwait(false)
            : await output.Text(SummaryText.Render(status.Value.Value, found.Value.Endpoint, ui: null), code).ConfigureAwait(false);
    }

    /// <summary>The 'sindri status' exit code: 1 unless the health is healthy (a server without health: 0).</summary>
    internal static int StatusExitCode(GetStatusResponse status) =>
        status.Health is { } health ? (health.Word == HealthWord.Healthy ? 0 : 1) : 0;

    /// <summary>'sindri stop [--agents]': the agent sessions go on without Sindri (issue 6025); --agents ends them with the stop.</summary>
    internal async Task<int> Stop(bool agents, CancellationToken ct)
    {
        var stopped = await client.Post<StopProcessRequest, StopProcessResponse>(agents ? "/sindri/stop?agents=true" : SindriRoutes.ServiceStop, body: null, ct).ConfigureAwait(false);
        if (stopped.IsError)
        {
            return await output.Error(stopped.Error).ConfigureAwait(false);
        }

        var response = stopped.Value.Value;
        var (sessions, code) = StopText.Sessions(agents, response);
        return await output.Text(string.Create(CultureInfo.InvariantCulture, $"stopped (pid {response.Pid}, epoch {response.Epoch} released); {sessions}\n"), code).ConfigureAwait(false);
    }

    /// <summary>'sindri views rebuild': starts the control plane if this CLI may (API spec §7), then posts RebuildViews and prints the sequence it recorded.</summary>
    internal async Task<int> RebuildViews(CancellationToken ct)
    {
        var down = ensureRunning is null ? null : await ensureRunning(ct).ConfigureAwait(false);
        if (down is not null)
        {
            return await output.Error(down).ConfigureAwait(false);
        }

        var accepted = await client.Post<RebuildViewsRequest, CommandAccepted>(SindriRoutes.ViewsRebuild, body: null, ct).ConfigureAwait(false);
        return accepted.IsError
            ? await output.Error(accepted.Error).ConfigureAwait(false)
            : await output.Text(string.Create(CultureInfo.InvariantCulture, $"views rebuild requested (sequence {accepted.Value.Value.Sequence})\n"), 0).ConfigureAwait(false);
    }
}
