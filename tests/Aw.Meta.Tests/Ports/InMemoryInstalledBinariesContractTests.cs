using Aw.Kernel.Testing;
using Aw.Meta.Core.Ports;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Ports;

[Lane(TestLane.Unit)]
public sealed class InMemoryInstalledBinariesContractTests : InstalledBinariesContract
{
    protected override IInstalledBinaries Create(IReadOnlyList<(string Name, string Revision, string[]? Paths)>? binaries)
    {
        var fake = new InMemoryInstalledBinaries();
        foreach (var (name, revision, paths) in binaries ?? [])
        {
            _ = fake.With(name, revision, paths);
        }

        return fake;
    }

    protected override IInstalledBinaries CreateWithUnreadable((string Name, string Revision, string[] Paths) readable, string unreadable) =>
        new InMemoryInstalledBinaries().With(readable.Name, readable.Revision, readable.Paths).WithUnreadable(unreadable);
}
