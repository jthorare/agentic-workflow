using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Host;
using Aw.Sindri.Infrastructure.Registration;
using Aw.Workshop.Core.Proxy;
using Aw.Workshop.Infrastructure;
using Aw.Workshop.Infrastructure.Proxy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Workshop.Proxy;

public sealed class WorkshopProxyRegistrationTests
{
    [Fact, Trait("Lane", "unit")]
    public void WorkshopInfrastructure_registers_IWorkshopProxy_and_JsonContext_round_trips_traffic_entry()
    {
        var options = SindriJson.CreateOptions();
        var services = new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(options)
            .AddWorkshopInfrastructure(static _ => null, "unused");

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        var proxy = provider.GetRequiredService<IWorkshopProxy>();
        _ = Assert.IsType<LoopbackWorkshopProxy>(proxy);

        var entry = new WorkshopTrafficEntry(1, "GET", "/api/orders", 200, 12, "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01", new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero), Uncovered: false);
        var json = AwJson.Serialize(entry, options);
        var roundTripped = AwJson.Deserialize<WorkshopTrafficEntry>(json, options);
        Assert.True(roundTripped.IsSuccess);
        Assert.Equal(entry, roundTripped.Value);
    }
}
