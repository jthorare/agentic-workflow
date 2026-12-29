using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Testing.Linear;

namespace Aw.Context.Tests.Linear;

[Trait("Lane", "unit")]
public sealed class FakeContextLinearProjectWritesContractTests : ContextLinearProjectWritesContract<FakeContextLinearProjectWrites>
{
    private static readonly LinearProjectView _project = new(
        ExternalId.From("00000000-0000-4000-8000-0000000000b1"), "Retry budget", Description: null, Url: null, "started", LeadId: null, StartDate: null, TargetDate: null, ["ENG"], FakeContextLinearProjectWrites.Now);

    protected override FakeContextLinearProjectWrites Create()
    {
        var writes = new FakeContextLinearProjectWrites();
        writes.SetLive(_project);
        return writes;
    }

    protected override ExternalId ExistingProject(FakeContextLinearProjectWrites writes) => _project.Id;

    protected override int Sent(FakeContextLinearProjectWrites writes) => writes.Calls.Count;

    protected override int WritesSent(FakeContextLinearProjectWrites writes) => writes.Calls.Count(static c => c.Method is not ("LiveProject" or "TeamProjects"));

    protected override IReadOnlyList<LinearClientId> ClientIdsSent(FakeContextLinearProjectWrites writes) => [.. writes.Calls.Select(static c => c.ClientId).OfType<LinearClientId>()];

    protected override void MakeNextWriteUnknown(FakeContextLinearProjectWrites writes) => writes.Next(new LinearProjectWriteUnknown());
}
