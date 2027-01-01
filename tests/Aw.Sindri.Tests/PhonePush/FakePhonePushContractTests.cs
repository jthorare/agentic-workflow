using Aw.Kernel.Testing;
using Aw.Sindri.Core.PhonePush;
using Aw.Sindri.Testing.PhonePush;

namespace Aw.Sindri.Tests.PhonePush;

[Lane(TestLane.Unit)]
public sealed class FakePhonePushContractTests : PhonePushContract
{
    protected override ValueTask<IPhonePush> Create(PushAddress gone)
    {
        var push = new FakePhonePush();
        push.Forgotten(gone);
        return ValueTask.FromResult<IPhonePush>(push);
    }
}
