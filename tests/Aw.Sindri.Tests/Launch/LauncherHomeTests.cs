using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Sandbox;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Launch;

[Lane(TestLane.Unit)]
public sealed class LauncherHomeTests
{
    [Fact]
    public void The_default_home_reaches_the_sandbox_without_an_environment_override()
    {
        const string home = "/Users/owner/.agentic-workflow/sindri-app";
        using var services = new ServiceCollection()
            .AddSindriLauncher(static key => key == "HOME" ? "/Users/owner" : null, new SindriFolders(home, home))
            .BuildServiceProvider();

        var options = services.GetRequiredService<LauncherOptions>();

        Assert.Equal(home, options.SindriHome);
        Assert.Equal(home + "/launch", options.LaunchDirectory);
    }
}
