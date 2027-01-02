using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Usage;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Boards;
using Aw.Sindri.Tests.StartSession;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>The golden of 'GET /sindri/agent-choices' (issue 5696): every agent a person can pick, with its models or why there are none, and why it can't start.</summary>
internal static class AgentChoicesScenarios
{
    internal const string Slug = "agent-choices";
    internal const string Listed = "listed";

    /// <summary>A host where every agent is installed, Antigravity is not signed in, Codex's model list is empty and Codex has 7.5 percent left, whatever this computer has.</summary>
    public static Task<GoldenHost> Start(CancellationToken ct) => GoldenHost.Start(temporary: true, ct, extra: static services => services
        .Replace(ServiceDescriptor.Singleton<IUsageLimitReader>(new FakeUsageLimitReader("codex", new UsageWindow("weekly", 92.5, new DateTimeOffset(2026, 1, 4, 0, 0, 0, TimeSpan.Zero)))
        {
            ObservedAt = new DateTimeOffset(2025, 12, 31, 23, 50, 0, TimeSpan.Zero),
        }))
        .Replace(ServiceDescriptor.Singleton<IStartChecks>(new FakeStartChecks { SignedOut = { "antigravity" } }))
        .Replace(ServiceDescriptor.Singleton<IModelCatalog>(new FakeModelCatalog()
            .With(AgentId.From("antigravity"), new ModelFacts("neon-low", "Neon Low", ModelSource.Discovered) { Efforts = EffortLevels.Antigravity })
            .With(AgentId.From("claude-code"), new ModelFacts("opus", "Opus", ModelSource.Catalog, 2) { Efforts = EffortLevels.Claude }, new ModelFacts("haiku", "Haiku", ModelSource.Catalog, 0) { Efforts = EffortLevels.Claude })
            .With(AgentId.From("cursor"), new ModelFacts("auto", "Auto", ModelSource.Discovered, 0)))));

    public static async Task<string> Answer(GoldenHost host) =>
        (await host.Http.Ask(Get("/sindri/agent-choices", ItemScenarios.Human(host)))).Body;
}
