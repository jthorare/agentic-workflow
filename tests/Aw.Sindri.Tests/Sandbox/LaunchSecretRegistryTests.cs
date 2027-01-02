using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Sandbox;

namespace Aw.Sindri.Tests.Sandbox;

[Lane(TestLane.Unit)]
public sealed class LaunchSecretRegistryTests : LaunchSecretsContract
{
    protected override ILaunchSecrets With(LaunchId launch, IReadOnlyDictionary<string, string> values)
    {
        var registry = new LaunchSecretRegistry();
        registry.Put(launch, values);
        return registry;
    }

    [Fact]
    public void A_forgotten_launch_has_no_values()
    {
        var registry = new LaunchSecretRegistry();
        registry.Put(A.FirstLaunchId, new Dictionary<string, string>(StringComparer.Ordinal) { ["AW_SINDRI_LAUNCH_SECRET"] = "p-1" });
        registry.Forget(A.FirstLaunchId);

        Assert.Empty(registry.For(A.FirstLaunchId));
    }
}
