using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Testing.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Binds <see cref="OpenPrIndexContract"/> to <see cref="FakeOpenPrIndex"/>.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeOpenPrIndexContractTests : OpenPrIndexContract
{
    protected override Task<IOpenPrIndex> Trusted(params (string Pr, bool Merged)[] closed) =>
        Task.FromResult<IOpenPrIndex>(new FakeOpenPrIndex().Answer(closed));

    protected override Task<IOpenPrIndex> TrustedPulls(params (string Pr, ClosedPull Pull)[] closed) =>
        Task.FromResult<IOpenPrIndex>(new FakeOpenPrIndex().AnswerPulls(closed));

    protected override Task<IOpenPrIndex> Untrusted(params (string Pr, bool Merged)[] closed) =>
        Task.FromResult<IOpenPrIndex>(new FakeOpenPrIndex().Answer(closed).Untrusted());
}
