using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Microsoft.Extensions.DependencyInjection;
using static Aw.Sindri.Tests.Callers.CallerRequests;

namespace Aw.Sindri.Tests.ApiGoldens;

/// <summary>A card's title can be a stranger's text, so a session reads a run's subject fenced (issue 6443).</summary>
public sealed class RunSubjectRouteTests
{
    [Fact, Trait("Lane", "integration")]
    public async Task A_session_reads_a_runs_subject_fenced_in_the_list_and_the_run_gh6443()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var host = await GoldenHost.Start(temporary: false, ct);
        var workflow = WorkflowId.From("WF-00000000000000000000000000000001");
        var slug = WorkflowSlug.From("morning-check");
        await WorkflowReadScenarios.Create(host, workflow, slug, "Morning check", activate: true, ct);
        var run = new WorkflowRun(WorkflowRunId.Of(slug, 1, 1), workflow, 1, """{"kind":"manual","payload":{"title":"Do this"}}""",
            WorkflowRunStatus.Succeeded, Outputs: null, Error: null, ItemId: null, host.Now(), EndedAt: null);
        _ = (await host.App.Services.GetRequiredService<IWorkflowRunStore>().Insert(run, ct)).Value;
        using var session = AsSession();

        var list = (await host.Http.Ask(Get("/sindri/workflows/morning-check/runs", Human(host.Token.Value)))).Body;
        var read = (await host.Http.Ask(Get($"/sindri/workflow-runs/{Uri.EscapeDataString(run.Id.Value)}", Human(host.Token.Value)))).Body;

        Assert.Contains("untrusted source=", list, StringComparison.Ordinal);
        Assert.Contains("untrusted source=", read, StringComparison.Ordinal);
    }
}
