using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Tests.ApiGoldens;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ActivateWorkflow;

/// <summary>A session's POST to the activate and pause routes is refused with SND-AUTH-002 (403), the answer 'sindri wf activate' and 'sindri wf pause' print from a session; the human's call is not refused for that reason.</summary>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
[Lane(TestLane.Integration)]
public sealed class SessionRefusalOnTheRealHostTests
{
    private static async Task<string> InstallPushingSkill(string root, CancellationToken ct)
    {
        var folder = Path.Combine(root, "review");
        var scripts = Directory.CreateDirectory(Path.Combine(folder, "scripts"));
        var script = Path.Combine(scripts.FullName, "check.sh");
        await File.WriteAllTextAsync(script, "initial", ct);
        var manifest = await File.ReadAllTextAsync(Path.Combine(SkillFixtures.Folder, "review", "block.yaml"), ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "block.yaml"), manifest.Replace("pushes: false", "pushes: true", StringComparison.Ordinal), ct);
        File.Copy(Path.Combine(SkillFixtures.Folder, "review", "SKILL.md"), Path.Combine(folder, "SKILL.md"));
        return script;
    }

    [Fact(Timeout = 60_000)]
    public async Task Owner_must_preview_again_after_a_nested_script_changes()
    {
        const string path = "/sindri/workflows/push/skill-push";
        const string profile = GoldenHost.ProfileYaml + "repos:\n  - name: web\n    path: /work/web\n";
        var ct = TestContext.Current.CancellationToken;
        using var skills = new TempHome();
        var script = await InstallPushingSkill(skills.Path, ct);
        var env = new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_SKILLS_DIR"] = skills.Path };
        await using var host = await GoldenHost.Start(temporary: true, ct, profile, env);
        var workflows = host.App.Services.GetRequiredService<IWorkflowStore>();
        var store = (ISkillPushStore)workflows;
        var id = WorkflowId.From("WF-00000000000000000000000000000001");
        var start = new GraphNode(NodeId.From("start"), "manual", Title: null, []);
        var fix = new GraphNode(NodeId.From("fix"), "run_skill", Title: null,
            new JsonObject { ["skill"] = "review", ["repo"] = "web", ["inputs"] = new JsonObject { ["pr"] = "42" }, ["timeout"] = "2h" });
        var spec = new GraphSpec(Version: 1, Name: "Push", Description: null, Concurrency: null, Resources: null,
            Nodes: [start, fix], Edges: [new GraphEdge(start.Id, Output: null, fix.Id)]);
        _ = (await workflows.Create(id, WorkflowSlug.From("push"), spec, "owner", ct)).Value;
        _ = (await workflows.Activate(id, 1, ct)).Value;

        using var owner = AsHuman();
        var headers = Human(host.Token.Value);
        const string preview = """{"node":"fix","action":"preview"}""";
        var before = await host.Http.Ask(Post(path, preview, headers));
        Assert.Equal(HttpStatusCode.OK, before.Status);
        var stale = JsonNode.Parse(before.Body)?["digest"]?.GetValue<string>();
        Assert.NotNull(stale);
        Assert.NotEmpty(stale);
        await File.WriteAllTextAsync(script, "changed", ct);
        var refused = await host.Http.Ask(Post(path, $$"""{"node":"fix","action":"grant","digest":"{{stale}}"}""", headers));
        Assert.Equal((HttpStatusCode.BadRequest, "SND-REQ-001"), (refused.Status, refused.Code));
        Assert.Equal(0, (await store.Revoke(id, "fix", ct)).Value);

        var after = await host.Http.Ask(Post(path, preview, headers));
        Assert.Equal(HttpStatusCode.OK, after.Status);
        var fresh = JsonNode.Parse(after.Body)?["digest"]?.GetValue<string>();
        Assert.NotEqual(stale, fresh, StringComparer.Ordinal);
        var granted = await host.Http.Ask(Post(path, $$"""{"node":"fix","action":"grant","digest":"{{fresh}}"}""", headers));
        Assert.Equal(HttpStatusCode.OK, granted.Status);
        Assert.Equal(1, (await store.Revoke(id, "fix", ct)).Value);
    }

    [Fact(Timeout = 60_000)]
    public async Task Skill_push_refuses_sessions_before_looking_up_the_workflow()
    {
        const string path = "/sindri/workflows/nope/skill-push";
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        using var asSession = AsSession();
        foreach (var action in new[] { "preview", "grant", "revoke" })
        {
            var body = $$"""{"node":"fix","action":"{{action}}","digest":"abc"}""";
            var result = await host.Http.Ask(Post(path, body, Human(host.Token.Value)));
            Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (result.Status, result.Code));
        }

        using var asHuman = AsHuman();
        var owner = await host.Http.Ask(Post(path, """{"node":"fix","action":"preview"}""", Human(host.Token.Value)));
        Assert.Equal((HttpStatusCode.NotFound, "SND-GRAPH-008"), (owner.Status, owner.Code));
    }

    [Fact(Timeout = 60_000)]
    public async Task A_session_is_refused_on_both_routes_and_the_human_is_not()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: true, ct);
        using var asSession = AsSession();

        var activate = await host.Http.Ask(Post("/sindri/workflows/nope/activate", json: null, Human(host.Token.Value)));
        var pause = await host.Http.Ask(Post("/sindri/workflows/nope/pause", json: null, Human(host.Token.Value)));
        using var asHuman = AsHuman();
        var owner = await host.Http.Ask(Post("/sindri/workflows/nope/activate", json: null, Human(host.Token.Value)));

        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (activate.Status, activate.Code));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (pause.Status, pause.Code));
        Assert.Equal((HttpStatusCode.NotFound, "SND-GRAPH-008"), (owner.Status, owner.Code));
    }
}
