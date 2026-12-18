using Aw.Kernel.Testing;
using Aw.Sindri.Core.Evolve;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Proposals;

/// <summary>The release and conditional-stage contract against the in-memory store.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeProposalStoreContractTests : ProposalStoreContract
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    protected override IProposalStore Create() => new FakeProposalStore(_clock);

    protected override void Advance(TimeSpan by) => _clock.Advance(by);
}
