using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Linear;
using Aw.Sindri.Core.Linear;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>
/// The Linear project write routes (boards spec D5, #4980): 'POST /linear/projects', 'POST /linear/projects/{project}/change' and 'POST /linear/projects/{project}/updates', and the owner's live read 'GET /linear/projects/{project}' (#5489), each in its endings, over a scripted
/// <see cref="FakeContextLinearProjectWrites"/> and ENG's lookups from <see cref="LinearReadScenarios"/>. Part of the 'LinearWrite' group: <see cref="LinearWriteScenarios"/> hands its rows here.
/// </summary>
internal static class LinearProjectWriteScenarios
{
    internal const string ClientId = "5d0a4f6e-3b1c-4c0e-9a57-2f1d8c9b7e02";
    internal const string ProjectId = "00000000-0000-4000-8000-0000000000b1";
    internal const string Joi = "00000000-0000-4000-8000-0000000000a1";
    internal const string Sam = "00000000-0000-4000-8000-0000000000a2";

    /// <summary>The (slug, scenario) pairs of this class.</summary>
    public static IReadOnlyList<(string Slug, string Scenario)> All { get; } =
    [
        ("linear-project-create", "applied"), ("linear-project-create", "unknown"), ("linear-project-create", "session"),
        ("linear-project-change", "applied"), ("linear-project-change", "already-applied"), ("linear-project-change", "conflict"),
        ("linear-project-update", "applied"), ("linear-project-update", "store-failed"), ("linear-project-update", "unknown"),
        ("linear-project-live", "found"), ("linear-project-live", "missing"), ("linear-project-live", "session"),
    ];

    /// <summary>Whether <paramref name="slug"/> and <paramref name="scenario"/> belong to this class.</summary>
    public static bool Handles(string slug, string scenario) => All.Contains((slug, scenario));

    /// <summary>Replaces the project writes' ports: Context's writes and the team's lookups.</summary>
    internal static void Wire(IServiceCollection services, FakeContextLinearProjectWrites writes)
    {
        ArgumentNullException.ThrowIfNull(services);
        _ = services.Replace(ServiceDescriptor.Singleton<IContextLinearProjectWrites>(writes));
        _ = services.Replace(ServiceDescriptor.Singleton<ILinearSideFacts>(LinearReadScenarios.Facts("linear-lookups", "eng")));
    }

    /// <summary>A host over <paramref name="writes"/> with the test profile approved and its views caught up.</summary>
    internal static async Task<GoldenHost> Start(FakeContextLinearProjectWrites writes, CancellationToken ct)
    {
        var host = await GoldenHost.Start(temporary: true, ct, ItemScenarios.ProfileYaml, extra: services => Wire(services, writes));
        await ViewScenarios.Approve(host, ct);
        await ViewScenarios.CatchUp(host, ct);
        return host;
    }

    /// <summary>Context's side of a scenario.</summary>
    internal static FakeContextLinearProjectWrites Writes(string slug, string scenario)
    {
        var writes = new FakeContextLinearProjectWrites();
        writes.SetLive(Live());
        if (scenario == "unknown")
        {
            writes.Next(new LinearProjectWriteUnknown());
        }
        else if ((slug, scenario) is ("linear-project-update", "store-failed"))
        {
            writes.Next(new LinearProjectUpdatePosted(
                new LinearProjectUpdateRow(ExternalId.From(ClientId), ExternalId.From(ProjectId), "atRisk", "The worker slipped a week.", ExternalId.From(Joi), FakeContextLinearProjectWrites.Now), Stored: false));
        }

        return writes;
    }

    /// <summary>The project the change and update rows act on.</summary>
    internal static LinearProjectView Live() => new(
        ExternalId.From(ProjectId), "Sync worker", "Retry budgets and backoff", "https://linear.app/acme/project/sync-worker-0a1b2c3d4e5f", "started", ExternalId.From(Joi), new DateOnly(2026, 1, 5), new DateOnly(2026, 2, 27), ["ENG"],
        new DateTimeOffset(2026, 1, 1, 10, 1, 0, TimeSpan.Zero));

    /// <summary>The request a scenario sends.</summary>
    internal static HttpRequestMessage Request(string slug, string scenario, (string Name, string Value)[] caller) => slug switch
    {
        "linear-project-live" => Get($"/sindri/linear/projects/{(scenario == "missing" ? Sam : ProjectId)}", caller),   // why: 'missing' asks for an id that is no project's
        "linear-project-create" => Post("/sindri/linear/projects",
            $$"""{"clientId":"{{ClientId}}","name":"Billing rewrite","teams":["ENG"],"description":"One invoice path","lead":"sam lee","startDate":"2026-01-12","targetDate":"2026-03-31"}""", caller),
        "linear-project-change" => Post($"/sindri/linear/projects/{ProjectId}/change", scenario switch
        {
            "conflict" => """{"opened":{"name":"Sync"},"set":{"name":"Sync worker v2"}}""",
            "already-applied" => """{"set":{"targetDate":"2026-02-27"}}""",
            _ => """{"opened":{"name":"Sync worker"},"set":{"name":"Sync worker v2","lead":null,"targetDate":"2026-03-06"}}""",
        }, caller),
        _ => Post($"/sindri/linear/projects/{ProjectId}/updates", $$"""{"clientId":"{{ClientId}}","health":"atRisk","body":"The worker slipped a week."}""", caller),
    };
}
