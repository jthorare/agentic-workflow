using System.Reflection;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Routes;

namespace Aw.Sindri.Contracts.Tests.Routes;

[Lane(TestLane.Unit)]
public sealed class ContractAttributesTests
{
    [Fact]
    public void A_request_record_carries_its_endpoint_and_its_command()
    {
        var endpoint = typeof(Asked).GetCustomAttribute<SindriEndpointAttribute>();
        var verb = typeof(Asked).GetCustomAttribute<SindriCliVerbAttribute>();

        Assert.Equal(("GET", "/sindri/ping"), (endpoint?.Method, endpoint?.Route));
        Assert.Equal(("ping", "Ask who answers."), (verb?.Verb, verb?.Summary));
    }

    [SindriEndpoint("GET", SindriRoutes.Ping)]
    [SindriCliVerb("ping", "Ask who answers.")]
    private sealed record Asked;
}
