using Aw.Kernel.Testing;
using Aw.Meta.Core.Ports;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Ports;

[Lane(TestLane.Unit)]
public sealed class InMemoryHookCostFilesContractTests : HookCostFilesContract
{
    protected override (IHookCostFiles Files, Action<string, string> Put) Create()
    {
        var fake = new InMemoryHookCostFiles();
        return (fake, (name, text) => fake.Put(name, text));
    }
}
