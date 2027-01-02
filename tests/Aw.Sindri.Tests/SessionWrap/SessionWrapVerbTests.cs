using Aw.Sindri.Client;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Locks;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.SessionWrap;

/// <summary>What the 'session wrap' verb sets up before it runs: here, that only a sandboxed session keeps its endpoint after a failed call.</summary>
[Lane(TestLane.Integration)]
public sealed class SessionWrapVerbTests
{
    // why: no '--launch' stops the wrap before it starts anything, and the client is set up by then
    [Theory]
    [InlineData("/s/sessions/L/secret", true)]
    [InlineData("/s/launches/L.secret", false)]
    public async Task Only_a_sandboxed_session_keeps_the_endpoint_that_worked(string proofFile, bool sandboxed)
    {
        await using var services = new ServiceCollection()
            .AddSingleton<ISindriHome>(new FakeSindriHome(sandboxed ? "/s/sessions/L" : "/s"))
            .AddSingleton<IScopeControl>(new FakeScopeControl(TimeProvider.System))
            .AddSingleton<ICgroupStats>(new FakeCgroupStats())
            .AddSingleton<IHeavyLockSweep, NoSweep>()
            .AddSingleton<IMemoryKills, NoKills>()     // asked for on macOS only
            .AddSingleton<IScopeRelease, NoRelease>()   // asked for on macOS only
            .BuildServiceProvider();
        using var client = new ControlPlaneClient(FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 42, 3), new Ping(42, 3)), SliceHarness.Json);

        _ = await SessionWrapVerb.Run([], client, services, name => string.Equals(name, "AW_SINDRI_LAUNCH_SECRET_FILE", StringComparison.Ordinal) ? proofFile : null,
            TestContext.Current.CancellationToken);

        Expect.Equal(sandboxed, client.KeepLast);
    }

    private sealed class NoSweep : IHeavyLockSweep
    {
        public int Sweep(string locksDir) => 0;
    }

    private sealed class NoKills : IMemoryKills
    {
        public Task<bool> Record(string unit, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class NoRelease : IScopeRelease
    {
        public void Release(string unit)
        {
        }
    }
}
