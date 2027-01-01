using System.Text.Json;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Errors;
using Aw.Sindri.Contracts.Json;

namespace Aw.Sindri.Contracts.Tests.Errors;

[Lane(TestLane.Unit)]
public sealed class ProblemWireTests
{
    private static readonly JsonSerializerOptions _json = AwJson.CreateOptions(SindriContractsJson.Resolver);

    [Fact]
    public void A_problem_with_fields_a_client_does_not_know_still_gives_its_code()
    {
        var read = AwJson.Deserialize<ProblemWire>("""{"type":"about:blank","title":"SND-REMOTE-004","status":503,"added":{"later":[1]}}"""u8, _json);

        Assert.Equal(SindriErrorCodes.RemoteOff, read.Value.Title);
    }

    [Fact]
    public void A_problem_without_a_title_is_read_as_no_code() =>
        Assert.Null(AwJson.Deserialize<ProblemWire>("{}"u8, _json).Value.Title);
}
