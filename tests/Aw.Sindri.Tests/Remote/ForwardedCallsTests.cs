using Aw.Kernel.Testing;
using Microsoft.Extensions.DependencyInjection;
using Link = Aw.RemoteLink.Core;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// The ssh link's three calls, as the Host composes them with the contract's routes, against Sindri's own remote port: a constant that differs from what the
/// server answers, or two paths in the wrong order, fails here.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class ForwardedCallsTests(RemoteHost host) : IClassFixture<RemoteHost>
{
    [Fact]
    public async Task The_composed_link_finds_Sindri_pairs_with_it_and_checks_its_credential()
    {
        var ct = TestContext.Current.CancellationToken;
        _ = await host.On();
        var http = host.App.Services.GetRequiredService<Link.ILinkHttp>();

        var reached = await http.Reached(host.RemotePort, ct);
        var paired = await http.Pair(host.RemotePort, new Link.PairCode(await host.MintCode()), "a linked computer", ct);
        var check = await http.Check(host.RemotePort, paired.Value.Credential, ct);
        var wrong = await http.Check(host.RemotePort, new Link.DeviceCredential("not-a-credential"), ct);

        Assert.Equal(new Link.ReachedAnswer(Link.ReachKind.Sindri, Link.InstallId.Create(host.InstallId).Value), reached);
        Assert.Equal(Link.CheckKind.Ok, check.Kind);
        Assert.Equal(Link.CheckKind.Lost, wrong.Kind);
    }
}
