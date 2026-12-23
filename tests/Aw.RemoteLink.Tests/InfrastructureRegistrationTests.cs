using Aw.RemoteLink.Core;
using Aw.RemoteLink.Infrastructure;
using Aw.RemoteLink.Testing;
using Aw.RemoteLink.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.RemoteLink.Tests;

public sealed class InfrastructureRegistrationTests
{
    [Fact, Trait("Lane", "unit")]
    public async Task An_app_that_gives_its_environment_and_its_http_adapter_gets_the_ssh_client()
    {
        var f = new LinkFixture();
        await using var provider = new ServiceCollection()
            .AddSingleton(new LinkEnvironment(f.Rig.Observer, f.Clock, "joi-phone"))
            .AddSingleton<ILinkHttp>(new FakeLinkHttp(f.Rig.Machine, f.Rig.Gate))
            .AddRemoteLinkInfrastructure()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

        Assert.IsNotType<FakeSshTransport>(provider.GetRequiredService<ISshTransport>());
    }
}
