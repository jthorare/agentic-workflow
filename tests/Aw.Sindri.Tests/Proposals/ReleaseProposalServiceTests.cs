using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Evolve;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.ReleaseProposal;
using Aw.Sindri.Testing;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Proposals;

/// <summary>Releasing is the owner's: a session is refused before the store is touched, and the owner's actor is recorded.</summary>
[Lane(TestLane.Unit)]
public sealed class ReleaseProposalServiceTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static CallerContext Caller(CallerClass kind) =>
        new(kind, Terminal: kind == CallerClass.Human, kind == CallerClass.Human ? "human:cli" : "session:s1", CommandId.From(new Guid(1, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1])), CorrelationId.From(new Guid(2, 0, 0, [0, 0, 0, 0, 0, 0, 0, 2])), Repo: null);

    private async Task<(FakeProposalStore Store, ProposalId Id)> Parked()
    {
        var store = new FakeProposalStore(_clock);
        var id = (await store.Save(ProposalSeeds.Saving("Run the tests"), Token)).Value.Id;
        _ = await store.Hold("skill:review", "Run the tests", Token);
        return (store, id);
    }

    [Fact]
    public async Task A_session_is_refused_and_the_proposal_stays_held()
    {
        var (store, id) = await Parked();
        var service = new ReleaseProposalService(store, new FixedCallerContextAccessor(Caller(CallerClass.Session)));

        var answer = await service.Handle(new ReleaseProposalRequest(id), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, answer.Error.Code);
        Assert.Equal(ProposalState.Held, (await store.Find(id, Token)).Value!.State);
    }

    [Fact]
    public async Task The_owner_releases_it_and_the_store_records_who()
    {
        var (store, id) = await Parked();
        var service = new ReleaseProposalService(store, new FixedCallerContextAccessor(Caller(CallerClass.Human)));

        var answer = await service.Handle(new ReleaseProposalRequest(id), Token);

        Assert.Equal(ProposalState.Proposed, answer.Value.Proposal.State);
        Assert.Equal("human:cli", (await store.Find(id, Token)).Value!.ReleasedBy);
    }
}
