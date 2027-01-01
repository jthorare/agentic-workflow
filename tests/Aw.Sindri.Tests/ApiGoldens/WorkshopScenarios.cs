using Aw.Kernel;
using Aw.Sindri.Core.Workshop;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>The goldens of the workshop routes (issue 7047): the steps before and after a person's approval, and the refusals. The repo's file is fixed; the approvals are the real store in the golden home.</summary>
internal static class WorkshopScenarios
{
    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } =
        [("workshop", "not-approved"), ("workshop", "approved"), ("workshop-approve", "approved"), ("workshop-approve", "changed"), ("workshop-approve", "session"),
            ("workshop-draft", "drafted"), ("workshop-draft-write", "written"), ("workshop-draft-write", "changed"), ("workshop-draft-write", "session"), .. WorkshopRunScenarios.All];

    /// <summary>Whether this class owns the scenario.</summary>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>True when it does.</returns>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Starts the host on the two-repo profile with a fixed workshop file.</summary>
    /// <param name="ct">Cancels the start.</param>
    /// <returns>The host.</returns>
    public static Task<GoldenHost> Start(CancellationToken ct) =>
        GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, extra: static services =>
        {
            _ = services.Replace(ServiceDescriptor.Singleton<IWorkshopFiles>(new FixedFiles()))
                .Replace(ServiceDescriptor.Singleton<IWorkshopDrafts>(new FixedDrafts()))
                .Replace(ServiceDescriptor.Singleton<IWorkshopOrigins>(new OwnCommits()));
            WorkshopRunScenarios.Use(services);
        });

    /// <summary>The scenario's body.</summary>
    /// <param name="host">The golden host.</param>
    /// <param name="slug">The route.</param>
    /// <param name="scenario">The scenario.</param>
    /// <returns>The body.</returns>
    public static async Task<string> Body(GoldenHost host, string slug, string scenario)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (WorkshopRunScenarios.Handles(slug, scenario))
        {
            return await WorkshopRunScenarios.Body(host, slug, scenario, FixedFiles.Plan.Hash);
        }

        var human = Human(host.Token.Value);
        var approve = $$"""{"hash":"{{(scenario == "changed" ? new string('0', 64) : FixedFiles.Plan.Hash)}}","repo":"demo"}""";
        if (slug == "workshop-approve")
        {
            using var session = scenario == "session" ? AsSession() : null;
            return (await host.Http.Ask(Post("/sindri/workshop/approve", approve, Human(host.Token.Value)))).Body;
        }

        if (slug == "workshop-draft")
        {
            return (await host.Http.Ask(Get("/sindri/workshop/draft?repo=demo", human))).Body;
        }

        if (slug == "workshop-draft-write")
        {
            using var session = scenario == "session" ? AsSession() : null;
            var write = $$"""{"hash":"{{(scenario == "changed" ? new string('0', 64) : FixedFiles.Plan.Hash)}}","repo":"demo"}""";
            return (await host.Http.Ask(Post("/sindri/workshop/draft/write", write, Human(host.Token.Value)))).Body;
        }

        if (scenario == "approved")
        {
            _ = await host.Http.Ask(Post("/sindri/workshop/approve", approve, human));
        }

        return (await host.Http.Ask(Get("/sindri/workshop?repo=demo", human))).Body;
    }

    private sealed class OwnCommits : IWorkshopOrigins
    {
        public ValueTask<WorkshopOrigin> Of(WorkshopTarget target, CancellationToken cancellationToken) => ValueTask.FromResult(new WorkshopOrigin(new string('c', 40), Doubt: null));
    }

    private sealed class FixedFiles : IWorkshopFiles
    {
        internal static WorkshopPlan Plan { get; } = WorkshopPlan.Create(
        [
            new WorkshopStep("install", WorkshopStepKind.Command, ["npm", "ci"], Dir: "web"),
            new WorkshopStep("api", WorkshopStepKind.Server, ["python3", "api.py", "{port}"], Ready: "/health", Settings: ".env"),
            new WorkshopStep("web", WorkshopStepKind.Server, ["npm", "run", "dev", "--", "--port", "{port}"], Dir: "web", Ready: "/", Open: true),
        ], [new WorkshopSettingsFile(".env", new string('a', 64), new Dictionary<string, string>(StringComparer.Ordinal) { ["MODE"] = "never shown", ["API_KEY"] = "never shown" })]).Value;

        public ValueTask<Result<WorkshopPlan>> Read(string worktree, CancellationToken cancellationToken) => ValueTask.FromResult<Result<WorkshopPlan>>(Plan);

        public string Normal(string path) => path;
    }

    private sealed class FixedDrafts : IWorkshopDrafts
    {
        public ValueTask<Result<WorkshopDraft>> Draft(string worktree, CancellationToken cancellationToken) => ValueTask.FromResult<Result<WorkshopDraft>>(
            new WorkshopDraft(FixedFiles.Plan, ["package-lock.json", "web/package.json"], ["Sindri sets PORT for 'api'. Check that its program reads it."], Exists: false));

        public ValueTask<Result<string>> Write(string worktree, WorkshopPlan plan, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<string>>("/work/demo/" + WorkshopPlan.RelativePath);
    }
}
