using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Tests.ApiGoldens;

namespace Aw.Sindri.Tests.Boards;

/// <summary>GET /sindri/agent-choices as shipped (issue 5696): the one form that the picker, the switch and the order of the agents read.</summary>
[Lane(TestLane.Integration)]
public sealed class AgentChoicesRouteTests
{
    [Fact(Timeout = 120_000)]
    public async Task Choices_name_every_agent_with_models_or_a_reason()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await AgentChoicesScenarios.Start(ct);

        using var answer = JsonDocument.Parse(await AgentChoicesScenarios.Answer(host));

        Assert.True(answer.RootElement.TryGetProperty("agents", out var listed), answer.RootElement.GetRawText());
        var agents = listed.EnumerateArray().ToList();
        Assert.Equal(["antigravity", "claude-code", "codex", "cursor"], agents.Select(static a => Text(a, "id")), StringComparer.Ordinal);
        Assert.Equal([false, true, true, true], agents.Select(static a => a.GetProperty("canStart").GetBoolean()));
        Assert.Equal(["not signed in", null, null, null], agents.Select(static a => Text(a, "why")), StringComparer.Ordinal);
        Assert.Equal([null, null, "its model list could not be read", null], agents.Select(static a => Text(a, "modelsProblem")), StringComparer.Ordinal);
        Assert.Equal(["neon-low", "haiku,opus", "", "auto"], agents.Select(static a => string.Join(',', Models(a).Select(static m => Text(m, "id")))), StringComparer.Ordinal);
        Assert.Equal(["none", "low", "medium", "high", "xhigh", "max"], EffortValues(Models(agents[0]).Single()), StringComparer.Ordinal);
        Assert.Equal(JsonValueKind.Null, Models(agents[0]).Single().GetProperty("effort").GetProperty("default").ValueKind);
        Assert.All(Models(agents[1]), static m =>
        {
            Assert.Equal(["low", "medium", "high", "xhigh", "max"], EffortValues(m), StringComparer.Ordinal);
            Assert.Equal(JsonValueKind.Null, m.GetProperty("effort").GetProperty("default").ValueKind);
        });
        Assert.Equal(JsonValueKind.Null, Models(agents[3]).Single().GetProperty("effort").ValueKind);
        Assert.Equal(["unknown", "unknown", "low", "unknown"], agents.Select(static a => Text(a, "room")), StringComparer.Ordinal);
        Assert.All(agents, static a => Assert.NotEqual(default, a.GetProperty("readAt").GetDateTimeOffset()));
    }

    private static string? Text(JsonElement of, string name) => of.GetProperty(name).GetString();

    private static JsonElement.ArrayEnumerator Models(JsonElement agent) => agent.GetProperty("models").EnumerateArray();

    private static IEnumerable<string?> EffortValues(JsonElement model) =>
        model.GetProperty("effort").GetProperty("values").EnumerateArray().Select(static v => v.GetString());
}
