using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Ids;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Aw.Sindri.Testing.Workflow;

// workflow_call (issue 6774): the run a request id started is found again, also by a new process.
public abstract partial class WorkflowRunStoreContract
{
    /// <summary>ByRequest finds every hand-started live run with that call id, never a re-run that copied the field, and none for an unknown id.</summary>
    /// <returns>The test.</returns>
    [Fact]
    public async Task ByRequest_finds_the_hand_started_runs_of_a_request_id()
    {
        var store = Create(new FakeTimeProvider(KnownInstants.Epoch));
        _ = (await store.Insert(Run(1) with { Trigger = "{\"kind\":\"rerun\",\"call\":{\"requestId\":\"r1\"}}" }, Token)).Value;
        _ = (await store.Insert(Run(2) with { Trigger = "{\"kind\":\"manual\",\"call\":{\"requestId\":\"r1\"}}" }, Token)).Value;

        _ = (await store.Insert(Run(3) with { Trigger = "{\"kind\":\"manual\",\"call\":{\"requestId\":\"r1\"}}" }, Token)).Value;

        var found = (await store.ByRequest(CallRequestId.From("r1"), Token)).Value;
        var none = (await store.ByRequest(CallRequestId.From("r2"), Token)).Value;

        Expect.Equal(2, found.Count);
        Expect.True(found.All(r => r.Id == Run(2).Id || r.Id == Run(3).Id));
        Expect.True(none.Count == 0);
    }
}
