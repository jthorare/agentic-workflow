using Aw.Sindri.Ui.Phone.Platform;

namespace Aw.Sindri.Ui.Phone.Tests.Words;

[Trait("Lane", "unit")]
public sealed class ApsEnvironmentTests
{
    [Theory]
    [InlineData(null, "production")]
    [InlineData("<dict></dict>", "production")]
    [InlineData("<key>aps-environment</key>\n\t\t<string>development</string>", "sandbox")]
    [InlineData("<key>aps-environment</key>\n\t\t<string>production</string>\n<string>development</string>", "production")]
    public void The_profile_says_which_service_the_address_is_for(string? profile, string service) =>
        Assert.Equal(service, ApsEnvironment.Of(profile, simulator: false));

    [Fact]
    public void A_simulators_address_is_for_the_sandbox() => Assert.Equal("sandbox", ApsEnvironment.Of(profile: null, simulator: true));
}
