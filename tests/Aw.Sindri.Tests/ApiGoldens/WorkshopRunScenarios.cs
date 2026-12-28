using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>The goldens of a workshop run's routes (issue 7047) over a fixed runner: the start with and without an approval, the runs as a person and as an agent session read them, and the stop.</summary>
internal static class WorkshopRunScenarios
{
    private const string Run = "/sindri/workshop/runs/" + FixedRunner.Id;

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } =
    [
        ("workshop-start", "started"), ("workshop-start", "not-approved"), ("workshop-start", "session"), ("workshop-runs", "listed"),
        ("workshop-runs-id", "ready"), ("workshop-runs-id", "session"), ("workshop-runs-id", "unknown"), ("workshop-runs-id-stop", "stopped"), ("workshop-runs-id-stop", "session"),
    ];

    /// <summary>Whether this class owns the scenario.</summary>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>True when it does.</returns>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Replaces the runner, so no golden starts a process.</summary>
    /// <param name="services">The host's services.</param>
    public static void Use(IServiceCollection services) => _ = services.Replace(ServiceDescriptor.Singleton<IWorkshopRunner>(new FixedRunner()));

    /// <summary>The scenario's body.</summary>
    /// <param name="host">The golden host.</param>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <param name="hash">The steps' hash.</param>
    /// <returns>The body.</returns>
    public static async Task<string> Body(GoldenHost host, string slug, string scenario, string hash)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (scenario == "started")
        {
            _ = await host.Http.Ask(Post("/sindri/workshop/approve", $$"""{"hash":"{{hash}}","repo":"demo"}""", Human(host.Token.Value)));
        }

        using var session = scenario == "session" ? AsSession() : null;
        var human = Human(host.Token.Value);
        return (await host.Http.Ask(slug switch
        {
            "workshop-start" => Post("/sindri/workshop/start", """{"repo":"demo"}""", human),
            "workshop-runs" => Get("/sindri/workshop/runs", human),
            "workshop-runs-id-stop" => Post(Run + "/stop", "{}", human),
            _ => Get(scenario == "unknown" ? "/sindri/workshop/runs/missing" : Run, human),
        })).Body;
    }

    private sealed class FixedRunner : IWorkshopRunner
    {
        internal const string Id = "00000000000000000000000000000007";

        private static readonly WorkshopRun _run = new(WorkshopRunId.From(Id), "demo", "/work/demo", WorkshopRunState.Ready, Detail: null, "http://127.0.0.1:4002/", KnownInstants.Epoch, EndedAt: null,
        [
            new WorkshopRunStep("install", WorkshopStepKind.Command, WorkshopStepState.Done, Port: null, ExitCode: 0, ["added 3 packages"]),
            new WorkshopRunStep("api", WorkshopStepKind.Server, WorkshopStepState.Ready, 4001, ExitCode: null, ["listening"]),
            new WorkshopRunStep("web", WorkshopStepKind.Server, WorkshopStepState.Ready, 4002, ExitCode: null, []),
        ]);

        public Result<WorkshopRun> Start(ApprovedWorkshop approved) =>
            _run with { State = WorkshopRunState.Starting, Url = null, Steps = [.. _run.Steps.Select(static s => s with { State = WorkshopStepState.Waiting, Port = null, ExitCode = null, Lines = [] })] };

        public IReadOnlyList<WorkshopRun> List() => [_run];

        public ValueTask<Result<WorkshopRun>> Stop(WorkshopRunId id, CancellationToken cancellationToken) => ValueTask.FromResult<Result<WorkshopRun>>(id == _run.Id
            ? _run with { State = WorkshopRunState.Stopped, Url = null, EndedAt = KnownInstants.Epoch.AddMinutes(1), Steps = [.. _run.Steps.Select(static s => s.Kind == WorkshopStepKind.Server ? s with { State = WorkshopStepState.Stopped } : s)] }
            : SindriErrors.WorkshopRunUnknown.With("no such run"));

        public ValueTask StopAll(CancellationToken cancellationToken) => ValueTask.CompletedTask;

        public ValueTask<int> Recover(CancellationToken cancellationToken) => ValueTask.FromResult(0);
    }
}
