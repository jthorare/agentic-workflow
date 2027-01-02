using Aw.Sindri.Core.Launch;

namespace Aw.Architecture.Tests;

/// <summary>Shared identifiers must be available without referencing the launcher or workflow engine.</summary>
[Trait("Lane", "integration")]
public sealed class LauncherSharedIdsTests
{
    [Theory]
    [InlineData("LaunchId", "Ids")]
    [InlineData("AgentId", "Ids")]
    [InlineData("InstanceAddress", "Ids")]
    [InlineData("ItemKey", "Ids")]
    [InlineData("RunToken", "Launch")]
    [InlineData("StepRuntime", "Launch")]
    public void Launcher_types_stay_in_their_owning_namespace(string name, string area)
    {
        var type = typeof(StepArgs).Assembly.GetTypes().Single(t => t.Name == name);

        Assert.Equal("Aw.Sindri.Core." + area, type.Namespace);
    }
}
