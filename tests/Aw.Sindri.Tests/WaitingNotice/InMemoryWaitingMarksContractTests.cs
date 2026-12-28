using Aw.Kernel.Testing;
using Aw.Sindri.Core.WaitingNotices;
using Aw.Sindri.Testing.WaitingNotice;

namespace Aw.Sindri.Tests.WaitingNotice;

[Lane(TestLane.Unit)]
public sealed class InMemoryWaitingMarksContractTests : WaitingMarksContract
{
    protected override IWaitingMarks Create() => new InMemoryWaitingMarks();
}
