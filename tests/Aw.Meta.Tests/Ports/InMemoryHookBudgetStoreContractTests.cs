using Aw.Kernel.Testing;
using Aw.Meta.Core.Ports;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Ports;

[Lane(TestLane.Unit)]
public sealed class InMemoryHookBudgetStoreContractTests : HookBudgetStoreContract
{
    protected override (IHookBudgetStore Store, Func<IReadOnlyList<string>> Flags) Create(IReadOnlyDictionary<string, string> environment)
    {
        var fake = new InMemoryHookBudgetStore();
        foreach (var (name, value) in environment)
        {
            fake.Environment[name] = value;
        }

        return (fake, () => [.. fake.Flags.Select(static f => $"{f.Session}.{f.Hook}={f.Text}").Order(StringComparer.Ordinal)]);
    }
}
