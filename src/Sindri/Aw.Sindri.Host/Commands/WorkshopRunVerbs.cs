using System.Globalization;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Workflows.Http;
using WorkshopRun = Aw.Sindri.Contracts.Home.Http.WorkshopRun;
using WorkshopRunState = Aw.Sindri.Contracts.Home.Http.WorkshopRunState;

namespace Aw.Sindri.Host.Commands;

/// <summary>
/// 'sindri workshop start|status|stop' (issue 7047). 'start' waits until the page answers and prints its address, or prints why the run ended; --no-wait returns at once. Exit 1 says a run ended that
/// should not have.
/// </summary>
/// <param name="client">The API client.</param>
/// <param name="output">Where the verbs write.</param>
/// <param name="clock">The time between two looks.</param>
internal sealed class WorkshopRunVerbs(ControlPlaneClient client, Output output, TimeProvider clock)
{
    private const string Runs = "/sindri/workshop/runs";

    private static readonly TimeSpan _look = TimeSpan.FromMilliseconds(500);

    /// <summary>Runs one of the three verbs.</summary>
    /// <param name="line">The parsed line.</param>
    /// <param name="worktree">The checkout it is about, or null.</param>
    /// <param name="ct">Cancels the call; a started app goes on.</param>
    /// <returns>The exit code.</returns>
    internal async Task<int> Run(WorkshopVerbLine line, string? worktree, CancellationToken ct) => line.Verb switch
    {
        "start" => await Start(line, worktree, ct).ConfigureAwait(false),
        "stop" => await Show(await client.Post<object?, WorkshopRun>($"{Runs}/{Uri.EscapeDataString(line.Operand ?? string.Empty)}/stop", body: null, ct).ConfigureAwait(false), line.Json).ConfigureAwait(false),
        _ when line.Operand is { } run => await Show(await client.Get<WorkshopRun>($"{Runs}/{Uri.EscapeDataString(run)}", ct).ConfigureAwait(false), line.Json).ConfigureAwait(false),
        _ => await List(await client.Get<ListWorkshopRunsResponse>(Runs, ct).ConfigureAwait(false), line.Json).ConfigureAwait(false),
    };

    private async Task<int> Start(WorkshopVerbLine line, string? worktree, CancellationToken ct)
    {
        var answer = await client.Post<StartWorkshopRequest, WorkshopRun>("/sindri/workshop/start", new StartWorkshopRequest(line.Repo, worktree), ct).ConfigureAwait(false);
        while (!line.NoWait && answer.IsSuccess && answer.Value.Value.State is WorkshopRunState.Starting or WorkshopRunState.Stopping)
        {
            await Task.Delay(_look, clock, ct).ConfigureAwait(false);
            answer = await client.Get<WorkshopRun>($"{Runs}/{answer.Value.Value.Id.Value}", ct).ConfigureAwait(false);
        }

        return await Show(answer, line.Json).ConfigureAwait(false);
    }

    private async Task<int> List(Result<ApiAnswer<ListWorkshopRunsResponse>> answer, bool json)
    {
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var runs = answer.Value.Value.Runs;
        return json ? await output.Raw(answer.Value.Body, 0).ConfigureAwait(false)
            : await output.Text(runs.Count == 0 ? "no app was started since Sindri started\n" : string.Concat(runs.Select(Text)), 0).ConfigureAwait(false);
    }

    private async Task<int> Show(Result<ApiAnswer<WorkshopRun>> answer, bool json)
    {
        if (answer.IsError)
        {
            return await output.Error(answer.Error).ConfigureAwait(false);
        }

        var run = answer.Value.Value;
        var exit = run.State is WorkshopRunState.Crashed or WorkshopRunState.Failed or WorkshopRunState.StillRunning ? 1 : 0;
        return json ? await output.Raw(answer.Value.Body, exit).ConfigureAwait(false) : await output.Text(Text(run), exit).ConfigureAwait(false);
    }

    private static string Text(WorkshopRun run)
    {
        var text = new StringBuilder().Append(CultureInfo.InvariantCulture, $"{run.Id}  {run.Repo}  {Name(run.State)}  {run.Worktree}\n");
        foreach (var step in run.Steps)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"  {step.Name}  {step.State.ToString().ToLowerInvariant()}{(step.Port is { } port ? string.Create(CultureInfo.InvariantCulture, $"  port {port}") : string.Empty)}\n");
            if (step.State == WorkshopStepState.Failed)
            {
                _ = text.AppendJoin(string.Empty, step.Lines.Select(static l => "    " + l + "\n"));
            }
        }

        _ = run.Detail is null ? text : text.Append(CultureInfo.InvariantCulture, $"  {run.Detail}\n");
        return (run.Url is null ? text : text.Append(CultureInfo.InvariantCulture, $"  {run.Url}\n")).ToString();
    }

    private static string Name(WorkshopRunState state) => state switch
    {
        WorkshopRunState.Starting => "starting",
        WorkshopRunState.Ready => "ready",
        WorkshopRunState.Stopping => "stopping",
        WorkshopRunState.StillRunning => "still running",
        WorkshopRunState.Stopped => "stopped",
        WorkshopRunState.Crashed => "stopped by a crash",
        WorkshopRunState.Failed => "failed",
        _ => state.ToString().ToLowerInvariant(),
    };
}
