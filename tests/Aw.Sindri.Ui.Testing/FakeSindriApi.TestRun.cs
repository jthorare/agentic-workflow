using Aw.Kernel;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.Testing;

/// <summary>The fake's test run of a workflow (#3200): POST /sindri/workflows/{slug}/test, and Activate with untestedOk. Both are recorded first; the test route waits on <see cref="TestWorkflowGate"/>.</summary>
internal sealed partial class FakeSindriApi
{
    private readonly List<(string Slug, bool WithModel)> _testedWorkflows = [];
    private readonly List<string> _untestedActivations = [];

    /// <summary>POST .../test's answer: a started fenced test run of revision 1 ("test 1" is occurrence 1,000,000,000). A refusal goes here as a problem answer.</summary>
    public RouteAnswer TestWorkflowAnswer { get; set; } = new(System.Net.HttpStatusCode.OK, """{"run":"morning-check@1:1000000000","slug":"morning-check","revision":1,"mode":"test"}""");

    /// <summary>Holds POST .../test until a test releases it (the call is recorded first).</summary>
    public TaskCompletionSource? TestWorkflowGate { get; set; }

    /// <summary>Every workflow a test run was started for and whether the model was asked for, in order.</summary>
    public IReadOnlyList<(string Slug, bool WithModel)> TestedWorkflows { get { lock (_gate) { return [.. _testedWorkflows]; } } }

    /// <summary>The workflows Activate was sent for with untestedOk, in order (they are in <see cref="ActivatedWorkflows"/> too).</summary>
    public IReadOnlyList<string> UntestedActivations { get { lock (_gate) { return [.. _untestedActivations]; } } }

    public async Task<Result<WorkflowTestStarted>> TestWorkflow(Uri api, string slug, bool withModel, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _testedWorkflows.Add((slug, withModel));
        }

        await WaitFor(TestWorkflowGate, cancellationToken).ConfigureAwait(false);
        return Answer<WorkflowTestStarted>(api, WorkflowRoutes.Test(slug), TestWorkflowAnswer);
    }

    public async Task<Result<WorkflowActivated>> ActivateUntestedWorkflow(Uri api, string slug, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            _untestedActivations.Add(slug);
            _activatedWorkflows.Add(slug);
        }

        await WaitFor(WorkflowStateGate, cancellationToken).ConfigureAwait(false);
        return Answer<WorkflowActivated>(api, WorkflowRoutes.Activate(slug), ActivateWorkflowAnswer);
    }
}
