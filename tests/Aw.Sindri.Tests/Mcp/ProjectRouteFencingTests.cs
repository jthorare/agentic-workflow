using System.Text.Json;
using Aw.Sindri.Tests.ApiGoldens;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>
/// GET /sindri/projects/{id} read as an agent session, through the real host (not <c language="text">FencePlan.OneProject</c> applied to hand-written JSON): every Linear-sourced or owner-written text of the card and each
/// project update body starts with the untrusted fence. A rename of one of those wire fields would leave its fence path matching nothing, and only this test would notice (issue 5157).
/// </summary>
public sealed class ProjectRouteFencingTests
{
    private const string Fence = "<untrusted source=\"sindri:project\">";

    [Fact(Timeout = 120_000), Trait("Lane", "integration")]
    public async Task A_session_reading_one_project_gets_each_text_field_and_each_update_body_fenced()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await ProjectScenarios.Start("projects-id", "attached", ct);

        var body = await ProjectScenarios.Body(host, "projects-id", "attached", ct, asSession: true);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var project = root.GetProperty("project");
        var updates = root.GetProperty("updates");
        Assert.True(updates.GetArrayLength() >= 2, body);
        Assert.All(
            new Dictionary<string, JsonElement>(StringComparer.Ordinal)
            {
                ["viewer"] = root.GetProperty("viewer"),
                ["project.name"] = project.GetProperty("name"),
                ["project.lead.name"] = project.GetProperty("lead").GetProperty("name"),
                ["project.notes"] = project.GetProperty("notes"),
            },
            field => Assert.StartsWith(Fence, field.Value.GetString(), StringComparison.Ordinal));
        for (var i = 0; i < updates.GetArrayLength(); i++)
        {
            Assert.StartsWith(Fence, updates[i].GetProperty("body").GetString(), StringComparison.Ordinal);
        }
    }
}
