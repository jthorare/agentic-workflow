using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Host.Forge;

namespace Aw.Sindri.Tests.Forge;

/// <summary>#5289: the forge's SSO refusal (AW-FORGE-010) gets its own Sindri code, so the PR page can say what to do; it is not "the forge is unavailable".</summary>
[Lane(TestLane.Unit)]
public sealed class PullErrorsForbiddenShapesTests
{
    [Fact]
    public void The_forges_sso_refusal_maps_to_SND_FORGE_006_and_keeps_the_forge_code_in_the_message()
    {
        var mapped = PullErrors.From(new Error("AW-FORGE-010", ErrorKind.Forbidden, "the organization needs this token authorized for SSO"));

        Assert.Equal("SND-FORGE-006", mapped.Code);
        Assert.Equal(ErrorKind.Forbidden, mapped.Kind);
        Assert.StartsWith("AW-FORGE-010:", mapped.Message, StringComparison.Ordinal);
    }
}
